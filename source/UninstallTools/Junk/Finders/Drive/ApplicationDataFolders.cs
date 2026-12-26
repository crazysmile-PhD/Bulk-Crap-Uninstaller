#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using Klocman;
using Klocman.Tools;
using UninstallTools.Junk.Confidence;
using UninstallTools.Junk.Containers;

namespace UninstallTools.Junk.Finders.Drive;

internal sealed partial class ApplicationDataHints
{
    private static readonly HashSet<string> CacheNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Cache", "CachedData", "CachedProfilesData", "Code Cache", "GPUCache", "DawnGraphiteCache",
        "DawnWebGPUCache", "GrShaderCache", "ShaderCache", "node-compile-cache", "Logs", "Crashpad", "Crash Reports"
    };

    internal static bool IsCacheDirectory(string name) => CacheNames.Contains(name) ||
        name.Length > 6 && name[^6] is '_' or '-' or ' ' or '.' && name.EndsWith("cache", StringComparison.OrdinalIgnoreCase);

    private static readonly string[] Menus =
    [
        Environment.GetFolderPath(Environment.SpecialFolder.Programs),
        Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms)
    ];

    private static bool IsMenu(string path) => Menus.Contains(path, StringComparer.OrdinalIgnoreCase);

    // Share directory listings across targets. Never walk an entire AppData tree:
    // descend into publisher and profile directories only after a name match.
    private readonly Dictionary<string, DirectoryInfo[]> _folders = new(StringComparer.OrdinalIgnoreCase);
    private ScanBudget _folderBudget = ScanBudget.FileTree();

    private DirectoryInfo[] Children(string path)
    {
        if (_folders.TryGetValue(path, out var children)) return children;
        try
        {
            return _folders[path] = Directory.Exists(path) && !FileSystemGuard.HasLink(path)
                ? FileSystemGuard.Directories(path, _folderBudget).ToArray() : [];
        }
        catch (Exception ex) when (!_folderBudget.Exhausted && ExternalFailure.Path(ex))
        {
            // Optional name suggestions must not invalidate unrelated, verified items.
            Trace.WriteLine(ex);
            return _folders[path] = [];
        }
    }

    private IEnumerable<FileSystemJunk> ReviewFolders(ApplicationUninstallerEntry target,
        HashSet<string> products, HashSet<string> publishers)
    {
        var names = products.Where(Usable).Select(Compact).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (TargetedReferences.ShortProductName(target) is { } abbreviation && Usable(abbreviation))
            names.Add(abbreviation);
        if (names.Count == 0) yield break;
        var companies = publishers.Select(Compact).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var matcher = new ProductNameMatcher(target);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in _roots)
        {
            var menu = IsMenu(root);
            foreach (var entry in Children(root))
            {
                var company = companies.Contains(Compact(entry.Name));
                // A publisher's directory can hold many other applications. Suggest
                // individual product children even when the company name is similar.
                if (company)
                    foreach (var child in Children(entry.FullName))
                        foreach (var hint in Match(child, nested: true, menu)) yield return hint;
                if (!company || names.Contains(Compact(entry.Name)))
                    foreach (var hint in Match(entry, nested: false, menu)) yield return hint;
            }
        }

        // An Electron app can leave its Node compilation cache in the installation
        // even when the rest of the directory isn't eligible for removal.
        var install = target.CapturedRegistryRoot ?? target.ConfirmedInstallLocation;
        if (FolderRemoval.IsCandidate(install) && Directory.Exists(install) && !FileSystemGuard.HasLink(install))
        {
            var cache = new DirectoryInfo(Path.Combine(install, @"resources\app\node-compile-cache"));
            if (cache.Exists && Available(cache))
            {
                var hint = new FileSystemJunk(cache, target, this);
                hint.Confidence.Add(ConfidenceRecords.ExplicitConnection);
                yield return hint;
            }
        }

        IEnumerable<FileSystemJunk> Match(DirectoryInfo folder, bool nested, bool menu)
        {
            if (!Usable(folder.Name)) yield break;
            var exact = names.Contains(Compact(folder.Name));
            if (!exact && matcher.Match(folder.Name) < 0) yield break;
            var path = folder.FullName;
            if (PathTools.IsFilesystemPathInsideBasePath(target.InstallLocation, path, true) ||
                PathTools.IsFilesystemPathInsideBasePath(path, target.InstallLocation, true) ||
                !Available(folder)) yield break;
            var similar = HasOtherOwner(Normalize(folder.Name), target);
            var match = exact ? ConfidenceRecords.ProductNamePerfectMatch : ConfidenceRecords.ProductNameDodgyMatch;
            // Names can justify listing a directory, never silently removing all
            // its unknown contents. Verified files keep their own evidence.
            FileSystemJunk Suggest(DirectoryInfo directory)
            {
                var item = new FileSystemJunk(directory, target, this);
                item.Confidence.Add(match with { Ambiguous = true });
                if (nested) item.Confidence.Add(ConfidenceRecords.CompanyNameMatch);
                if (similar) item.Confidence.Add(ConfidenceRecords.UsedBySimilarNamedApp);
                return item;
            }
            yield return Suggest(folder);
            if (menu) yield break;
            if (IncludeProfileData)
                foreach (var file in ReviewFiles(folder, target)) yield return file;
            // CleanupReview validates each directory independently. A protected
            // draft or session in a profile does not hide its separate caches.
            foreach (var child in Children(path))
            {
                if (IsCacheDirectory(child.Name) && Available(child)) yield return Suggest(child);
                if (!child.Name.Equals("User Data", StringComparison.OrdinalIgnoreCase)) continue;
                foreach (var profile in Children(child.FullName))
                {
                    if (IsCacheDirectory(profile.Name) && Available(profile)) yield return Suggest(profile);
                    if (!profile.Name.Equals("Default", StringComparison.OrdinalIgnoreCase) &&
                        !(profile.Name.StartsWith("Profile ", StringComparison.OrdinalIgnoreCase) &&
                          int.TryParse(profile.Name.AsSpan(8), NumberStyles.None, CultureInfo.InvariantCulture, out _))) continue;
                    foreach (var cache in Children(profile.FullName))
                        if (IsCacheDirectory(cache.Name) && Available(cache)) yield return Suggest(cache);
                }
            }
        }

        bool Available(DirectoryInfo directory) => seen.Add(directory.FullName) &&
            !RecoveryData.IsProtectedPath(directory.FullName) && !FileSystemGuard.HasLink(directory.FullName) &&
            FolderRemoval.IsCandidate(directory.FullName);
    }

    private static bool Usable(string name) => name.Length >= 3 && !SharedNames.Contains(name) &&
        !CacheNames.Contains(name) && TargetedReferences.SafeName(name);

    private static string Compact(string name) =>
        name.Replace(" ", "", StringComparison.Ordinal).Replace("-", "", StringComparison.Ordinal)
            .Replace("_", "", StringComparison.Ordinal);
}
