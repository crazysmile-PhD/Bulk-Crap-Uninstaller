#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Klocman;
using Klocman.Tools;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Factory.InfoAdders;

namespace BulkCrapUninstaller.Functions;

// File, shortcut, window and directory pickers all enter here. A user-picked
// location can identify a single installation, never a batch by substring.
internal static class ApplicationTargets
{
    internal static List<DirectoryInfo> Directories(IEnumerable<string> files, Func<string, string?>? shortcut = null)
    {
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<DirectoryInfo>();
        foreach (var file in files)
        {
            try
            {
                var directory = Resolve(file, shortcut ?? WindowsTools.ResolveShortcut);
                if (directory != null && paths.Add(directory.FullName)) result.Add(directory);
            }
            catch (Exception ex) when (ExternalFailure.Deployment(ex))
            {
                Trace.WriteLine(ex);
            }
        }
        return result;
    }

    private static DirectoryInfo? Resolve(string? file, Func<string, string?> shortcut)
    {
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (!string.IsNullOrWhiteSpace(file) && Path.IsPathFullyQualified(file))
        {
            var path = Path.GetFullPath(file);
            if (visited.Count >= 16 || !visited.Add(path) ||
                !RemovalLocations.Default.Allows(path, false) || FileSystemGuard.HasLink(path)) return null;
            var folder = Directory.Exists(path);
            if (!folder && !File.Exists(path)) return null;
            if (!folder && path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                file = shortcut(path);
                continue;
            }
            var parent = folder ? new DirectoryInfo(path) : Directory.GetParent(path);
            return parent == null || UninstallToolsGlobalConfig.IsSystemDirectory(parent) ? null : parent;
        }
        return null;
    }

    internal static List<ApplicationUninstallerEntry> Find(InventorySnapshot inventory,
        IEnumerable<DirectoryInfo> directories, bool generateQuiet, CancellationToken token)
    {
        if (!inventory.CanClean) return [];
        var locations = new RemovalLocations(inventory.CustomProgramFiles);
        var installed = inventory.Entries
            .Select(app => (App: app, Path: PathTools.NormalizeFilesystemPathForComparison(app.InstallLocation)))
            .Where(item => item.Path != null).ToArray();
        var result = new List<ApplicationUninstallerEntry>();
        InfoAdderManager? enrich = null;
        foreach (var folder in directories)
        {
            token.ThrowIfCancellationRequested();
            if (!folder.Exists || FileSystemGuard.HasLink(folder.FullName) || !locations.Allows(folder.FullName, true) ||
                UninstallToolsGlobalConfig.IsSystemDirectory(folder)) return [];
            var path = PathTools.NormalizeFilesystemPathForComparison(folder.FullName);
            if (path == null) return [];
            ApplicationUninstallerEntry? owner = null;
            var length = -1;
            var ambiguous = false;
            var containsOthers = false;
            foreach (var candidate in installed)
            {
                if (candidate.Path == null) continue;
                if (PathTools.ContainsNormalizedPath(path, candidate.Path, false)) containsOthers = true;
                if (candidate.Path.Length < length || !PathTools.ContainsNormalizedPath(candidate.Path, path, true)) continue;
                ambiguous = candidate.Path.Length == length;
                owner = candidate.App;
                length = candidate.Path.Length;
            }
            // Do not turn a shared host (e.g. an entire library) into a target.
            if (ambiguous || containsOthers) return [];
            // A random child of a vendor or game library does not identify its
            // parent. Accept only the registered directory or a known binary folder.
            if (owner != null && length != path.Length &&
                owner.SortedExecutables?.Any(exe => PathTools.PathsEqual(folder.FullName, Path.GetDirectoryName(exe))) != true)
                return [];
            if (owner == null)
            {
                var discovered = DirectoryFactory.ScanDirectory(folder, [], error => throw error);
                if (discovered.Count != 1 || !PathTools.PathsEqual(folder.FullName, discovered[0].InstallLocation))
                    return [];
                owner = discovered[0];
                enrich ??= new InfoAdderManager(generateQuiet);
                enrich.AddMissingInformation(owner, msiProducts: []);
            }
            if (owner.IsProtected || !locations.Allows(owner.InstallLocation, true)) return [];
            if (result.All(other => !PathTools.PathsEqual(other.InstallLocation, owner.InstallLocation))) result.Add(owner);
        }
        token.ThrowIfCancellationRequested();
        return result;
    }
}
