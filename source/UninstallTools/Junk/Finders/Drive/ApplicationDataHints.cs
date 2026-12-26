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
    internal string LocalRoot { get; init; } = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    private (ApplicationUninstallerEntry App, string Product, string Publisher)[] _owners = [];

    public string CategoryName => Localisation.Junk_Drive_GroupName;

    public void Setup(ICollection<ApplicationUninstallerEntry> allUninstallers) =>
        _owners = allUninstallers.Concat(batch).Distinct()
            .Select(app => (app, Normalize(app.DisplayName), Normalize(app.PublisherTrimmed))).ToArray();

    public IEnumerable<IJunkResult> FindJunk(ApplicationUninstallerEntry target)
    {
        if (!RemovalPolicy.CanSuggestByName(target)) yield break;
        foreach (var source in target.FactoryFiles)
        {
            if (!HasOtherOwner(source.Product, target) && source.Review(target) is { } copy)
                yield return copy;
        }
        var publishers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (TargetedReferences.SafeName(target.Publisher)) publishers.Add(target.Publisher);
        if (TargetedReferences.SafeName(target.PublisherTrimmed)) publishers.Add(target.PublisherTrimmed);

        foreach (var name in TargetedReferences.ProductNames(target, null))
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

    private bool HasOtherOwner(string name, ApplicationUninstallerEntry target) =>
        _owners.Any(owner => owner.App != target &&
            (owner.Publisher.Equals(name, StringComparison.OrdinalIgnoreCase) ||
             owner.Product.Contains(name, StringComparison.OrdinalIgnoreCase)));

    private static string Normalize(string name) => name.Replace('_', ' ').Trim();
}
