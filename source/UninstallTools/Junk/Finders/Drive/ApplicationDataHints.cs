using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Klocman;
using Klocman.Tools;
using UninstallTools.Junk.Confidence;
using UninstallTools.Junk.Containers;
using UninstallTools.Properties;

namespace UninstallTools.Junk.Finders.Drive;

internal sealed class ApplicationDataHints(IReadOnlyCollection<ApplicationUninstallerEntry> batch,
    IEnumerable<string> roots) : IJunkCreator
{
    private static readonly HashSet<string> SharedNames = new(UninstallToolsGlobalConfig.QuestionableDirectoryNames,
        StringComparer.OrdinalIgnoreCase)
    {
        "AppData", "Application Data", "Packages", "Package Cache", "PackageCaches", "Apps", "System",
        "Cache", "Code Cache", "CrashDumps", "Logs", "Temp", "Programs", "Updates", "Updater",
        "Update", "Shared", "Common", "Documents", "Default", "User Data", "Local", "LocalLow", "Roaming"
    };
    private readonly string[] _roots = roots.Where(WindowsCommands.IsDrivePath)
        .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    private readonly ScanBudget _cacheBudget = ScanBudget.FileTree();
    private readonly ScanBudget _profileBudget = new(100_000, 2L * 1024 * 1024 * 1024);
    internal bool IncludeProfileData { get; init; }
    internal string HomeRoot { get; init; } = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    internal string LocalRoot { get; init; } = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    internal string RoamingRoot { get; init; } = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    private (ApplicationUninstallerEntry App, string Product, string Publisher)[] _owners = [];

    public string CategoryName => Localisation.Junk_Drive_GroupName;

    public void Setup(ICollection<ApplicationUninstallerEntry> allUninstallers) =>
        _owners = allUninstallers.Concat(batch).Distinct()
            .Select(app => (app, Normalize(app.DisplayName), Normalize(app.PublisherTrimmed))).ToArray();

    public IEnumerable<IJunkResult> FindJunk(ApplicationUninstallerEntry target)
    {
        if (!RemovalPolicy.CanSuggestByName(target)) yield break;
        if (_roots.Contains(RoamingRoot, StringComparer.OrdinalIgnoreCase))
        {
            if (IsCode(target) && !_owners.Any(owner => owner.App != target &&
                    (IsCode(owner.App) || owner.Product.Equals("Code", StringComparison.OrdinalIgnoreCase))))
            {
                foreach (var item in VerifiedCache.Find(target, "Code", RoamingRoot, false, _cacheBudget, editor: true))
                    yield return item;
                if (IncludeProfileData)
                    foreach (var file in ProfileFile.Electron(target, "Code", RoamingRoot, HomeRoot, _profileBudget))
                        yield return file;
            }

            if (IncludeProfileData && ProfileSettings.Product(target) is { } product && !HasOtherOwner(product, target))
                foreach (var file in ProfileFile.Electron(target, product, RoamingRoot, HomeRoot, _profileBudget))
                    yield return file;

            if (_roots.Contains(LocalRoot, StringComparer.OrdinalIgnoreCase) &&
                FirefoxCache.Installation(target) is { } install &&
                !_owners.Any(owner => owner.App != target &&
                    string.Equals(FirefoxCache.Installation(owner.App), install, StringComparison.OrdinalIgnoreCase)))
            {
                foreach (var item in VerifiedCache.Browser(target, install, LocalRoot, RoamingRoot, _cacheBudget))
                    yield return item;
                if (IncludeProfileData)
                    foreach (var file in ProfileFile.Firefox(target, install, LocalRoot, RoamingRoot, _profileBudget))
                        yield return file;
            }
        }
        foreach (var source in target.FactoryFiles)
        {
            if (!HasOtherOwner(source.Product, target) && source.Review(target) is { } copy)
                yield return copy;
        }
        var publishers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (TargetedReferences.SafeName(target.Publisher)) publishers.Add(target.Publisher);
        if (TargetedReferences.SafeName(target.PublisherTrimmed)) publishers.Add(target.PublisherTrimmed);

        var products = TargetedReferences.ProductNames(target, null);
        if (target.CapturedRegistryExecutable is { } executable)
        {
            // A verified executable may supply the profile name when the display
            // name also contains a version or edition. Do not guess publisher roots.
            var stem = Path.GetFileNameWithoutExtension(executable);
            if (TargetedReferences.SafeName(stem) && stem.Length >= 4 &&
                target.DisplayName.StartsWith(stem, StringComparison.OrdinalIgnoreCase))
                products.Add(stem);
        }
        if (_roots.Contains(LocalRoot, StringComparer.OrdinalIgnoreCase) &&
            target.CapturedRegistryExecutable is { } main &&
            Path.GetFileNameWithoutExtension(main) is { Length: >= 4 } stemName &&
            TargetedReferences.SafeName(stemName) && !SharedNames.Contains(stemName) &&
            !HasOtherOwner(stemName, target) && Directory.Exists(LocalRoot) && !FileSystemGuard.HasLink(LocalRoot))
        {
            // The updater can use a package identifier instead of the display name.
            // Check only the installer in a local updater folder. The identifier is
            // never used as evidence to recycle an unrelated profile or its caches.
            foreach (var folder in FileSystemGuard.Directories(LocalRoot, _cacheBudget))
            {
                const string suffix = "-updater";
                if (!folder.Name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) continue;
                var id = folder.Name[..^suffix.Length];
                if (products.Contains(id) || !TargetedReferences.SafeName(id) ||
                    !id.TrimStart('@').StartsWith(stemName, StringComparison.OrdinalIgnoreCase) ||
                    HasOtherOwner(id, target) || RecoveryData.IsProtectedPath(folder.FullName)) continue;
                foreach (var file in VerifiedCache.Find(target, id, LocalRoot, true, _cacheBudget, updaterOnly: true))
                    yield return file;
            }
        }

        foreach (var name in products)
        {
            var normalized = Normalize(name);
            if (normalized.Length < 3 || SharedNames.Contains(normalized) || HasOtherOwner(normalized, target))
                continue;

            foreach (var root in _roots)
            {
                foreach (var file in VerifiedCache.Find(target, name, root,
                             PathTools.PathsEqual(root, LocalRoot), _cacheBudget)) yield return file;
                if (Candidate(Path.Combine(root, name)) is { } direct) yield return direct;
                foreach (var publisher in publishers)
                    if (Candidate(Path.Combine(root, publisher, name)) is { } nested) yield return nested;
            }
        }

        FileSystemJunk? Candidate(string path)
        {
            if (PathTools.IsFilesystemPathInsideBasePath(target.InstallLocation, path, true) ||
                PathTools.IsFilesystemPathInsideBasePath(path, target.InstallLocation, true) ||
                !Directory.Exists(path) || FileSystemGuard.HasLink(path) || !FolderRemoval.IsCandidate(path))
                return null;

            var hint = new FileSystemJunk(new DirectoryInfo(path), target, this);
            hint.Confidence.Add(new ConfidenceRecord(0) { Ambiguous = true });
            return hint;
        }
    }

    private static bool IsCode(ApplicationUninstallerEntry app) =>
        string.Equals(app.Publisher, "Microsoft Corporation", StringComparison.OrdinalIgnoreCase) &&
        (app.DisplayName.Equals("Microsoft Visual Studio Code (User)", StringComparison.OrdinalIgnoreCase) ||
         app.DisplayName.Equals("Microsoft Visual Studio Code", StringComparison.OrdinalIgnoreCase));

    private bool HasOtherOwner(string name, ApplicationUninstallerEntry target) =>
        _owners.Any(owner => owner.App != target &&
            (owner.Publisher.Equals(name, StringComparison.OrdinalIgnoreCase) ||
             owner.Product.Contains(name, StringComparison.OrdinalIgnoreCase)));

    private static string Normalize(string name) => name.Replace('_', ' ').Trim();
}
