#nullable enable
using System;
using System.Collections.Generic;
using Klocman.Tools;
using UninstallTools.Factory;
using UninstallTools.Junk.Containers;

namespace UninstallTools.Junk;

// Index the full inventory once. Deleting a parent covers every product below it,
// whereas deleting a child must also respect the product that owns its parent.
internal sealed class CleanupOwnership
{
    private readonly PathOwnershipIndex _files = new();
    private readonly PathOwnershipIndex _registrations = new('\\');

    internal CleanupOwnership(IEnumerable<ApplicationUninstallerEntry> inventory)
    {
        foreach (var app in inventory)
        {
            _files.Add(PathTools.NormalizeFilesystemPathForComparison(app.InstallLocation), app);
            _files.Add(PathTools.NormalizeFilesystemPathForComparison(app.UninstallerLocation), app);
            _files.Add(PathTools.NormalizeFilesystemPathForComparison(app.UninstallerFullFilename), app);
            foreach (var marker in app.InstallerFiles ?? [])
                _files.Add(PathTools.NormalizeFilesystemPathForComparison(marker), app);
            foreach (var executable in app.SortedExecutables ?? [])
                _files.Add(PathTools.NormalizeFilesystemPathForComparison(executable), app);

            if (!string.IsNullOrWhiteSpace(app.RegistryPath))
                _registrations.Add(RegistryPath(app.RegistryPath), app);
        }
    }

    internal bool HasExclusiveFolder(ApplicationUninstallerEntry target)
    {
        var path = PathTools.NormalizeFilesystemPathForComparison(target.InstallLocation);
        return path != null && !_files.HasOtherOwnerBelow(path, target) && !_files.HasOtherOwnerAbove(path, target, out _);
    }

    internal bool CanRemove(IJunkResult item)
    {
        var app = item.Application;
        if (item is RegistryKeyJunk key)
        {
            var path = RegistryPath(key.FullRegKeyPath);
            return !_registrations.HasOtherOwnerAbove(path, app, out _) &&
                   (key is RegistryValueJunk || !_registrations.HasOtherOwnerBelow(path, app));
        }

        if (item is StartupJunkNode startup)
        {
            var executable = PathTools.NormalizeFilesystemPathForComparison(startup.Entry.CommandFilePath);
            return executable != null && !_files.HasOtherOwnerAbove(executable, app, out _);
        }
        if (item is not FileSystemJunk file) return true;
        if (!file.CanReview) return false;
        var candidate = PathTools.NormalizeFilesystemPathForComparison(file.ReviewedPath);
        if (candidate == null || _files.HasOtherOwnerBelow(candidate, app) ||
            PathTools.IsFilesystemPathInsideBasePath(file.ReviewedPath, UninstallToolsGlobalConfig.AssemblyLocation, true))
            return false;

        if (!_files.HasOtherOwnerAbove(candidate, app, out var host)) return true;
        // A nested installation owns its own tree. Steam also identifies per-ID caches.
        var target = PathTools.NormalizeFilesystemPathForComparison(app?.InstallLocation);
        return PathTools.ContainsNormalizedPath(host, target, false) &&
               (item.Source is SteamFactory || PathTools.ContainsNormalizedPath(target, candidate, true));
    }

    private static string RegistryPath(string path)
    {
        try { path = RegistryKeyJunk.CanonicalPath(path); }
        catch (ArgumentException) { /* Preserve nonstandard inventory paths for comparison. */ }
        return path;
    }
}

// Filesystem comparison keys use '/'. In the registry only a backslash is a separator.
internal sealed class PathOwnershipIndex(char delimiter = '/')
{
    // Null means multiple distinct owners, including when the candidate has no application.
    private readonly Dictionary<string, ApplicationUninstallerEntry?> _exact = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ApplicationUninstallerEntry?> _trees = new(StringComparer.OrdinalIgnoreCase);

    internal void Add(string? path, ApplicationUninstallerEntry app)
    {
        if (string.IsNullOrEmpty(path)) return;
        Register(_exact, path);
        for (var current = path; current != null; current = Parent(current))
            Register(_trees, current);

        void Register(Dictionary<string, ApplicationUninstallerEntry?> owners, string key)
        {
            if (!owners.TryAdd(key, app) && owners[key] != app) owners[key] = null;
        }
    }

    internal bool HasOtherOwnerBelow(string path, ApplicationUninstallerEntry? app) =>
        _trees.TryGetValue(path, out var owner) && (owner == null || owner != app);

    internal bool HasOtherOwnerAbove(string path, ApplicationUninstallerEntry? app, out string? host)
    {
        for (host = path; host != null; host = Parent(host))
            if (_exact.TryGetValue(host, out var owner) && (owner == null || owner != app)) return true;
        return false;
    }

    private string? Parent(string path)
    {
        var separator = path.LastIndexOf(delimiter, StringComparison.Ordinal);
        return separator > 0 ? path[..separator] : null;
    }
}
