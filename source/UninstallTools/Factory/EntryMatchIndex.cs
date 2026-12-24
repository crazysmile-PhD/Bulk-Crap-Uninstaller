#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Klocman.Tools;

namespace UninstallTools.Factory;

// An exact match outranks every combination of metadata scores. Keep the original
// inventory order for ties, including ties between different kinds of exact match.
internal sealed class EntryMatchIndex
{
    private readonly Dictionary<string, SortedSet<int>> _locations = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, SortedSet<int>> _commands = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, SortedSet<int>> _uninstallerParents = new(StringComparer.OrdinalIgnoreCase);
    private readonly bool _includeParents;
    private readonly ApplicationUninstallerEntry[] _entries;

    internal EntryMatchIndex(IEnumerable<ApplicationUninstallerEntry> entries, bool includeParents)
    {
        _includeParents = includeParents;
        _entries = entries.ToArray();
        for (var i = 0; i < _entries.Length; i++) Update(i, true);
    }

    internal ApplicationUninstallerEntry this[int index] => _entries[index];

    internal int Find(ApplicationUninstallerEntry entry)
    {
        // Package actions are intentionally never imported into another entry.
        if (entry.Package != null) return -1;
        var first = int.MaxValue;
        if (!string.IsNullOrEmpty(entry.InstallLocation))
        {
            Probe(_locations, PathTools.NormalizePath(entry.InstallLocation));
            if (entry.IsOrphaned && DirectoryKey(entry.InstallLocation) is { } path)
                Probe(_uninstallerParents, path);
        }
        if (!string.IsNullOrEmpty(entry.UninstallString))
            Probe(_commands, PathTools.NormalizePath(entry.UninstallString));
        if (first != int.MaxValue) return first;
        // An orphan with an explicit location is never an alias of an unrelated
        // installation with a similar name. Avoid the full fuzzy search on misses.
        if (entry.IsOrphaned && !string.IsNullOrEmpty(entry.InstallLocation)) return -1;

        var best = -1;
        var bestScore = 0;
        for (var i = 0; i < _entries.Length; i++)
        {
            if (!CanCombine(_entries[i], entry, exactMatch: false)) continue;
            var score = ApplicationEntryTools.ScoreMetadata(_entries[i], entry);
            if (score <= bestScore) continue;
            best = i;
            bestScore = score;
        }
        return best;

        void Probe(Dictionary<string, SortedSet<int>> keys, string key)
        {
            if (!keys.TryGetValue(key, out var indices)) return;
            foreach (var index in indices)
            {
                if (index >= first) break;
                if (!CanCombine(_entries[index], entry, exactMatch: true)) continue;
                first = index;
                break;
            }
        }
    }

    // A common folder is not evidence that two uninstallers own each other's files.
    // Keep conflicting targets visible to the ownership check, even on an exact path hit.
    private static bool CanCombine(ApplicationUninstallerEntry left, ApplicationUninstallerEntry right, bool exactMatch)
    {
        if (left.Package != null || right.Package != null) return false;
        if (left.UninstallerKind == UninstallerType.StoreApp || right.UninstallerKind == UninstallerType.StoreApp)
            return left.UninstallerKind == right.UninstallerKind && !string.IsNullOrEmpty(left.CacheIdOverride) &&
                string.Equals(left.CacheIdOverride, right.CacheIdOverride, StringComparison.Ordinal);
        var haveProducts = left.BundleProviderKey != Guid.Empty && right.BundleProviderKey != Guid.Empty;
        var haveKeys = !string.IsNullOrEmpty(left.RegistryPath) && !string.IsNullOrEmpty(right.RegistryPath);
        if (haveProducts && left.BundleProviderKey != right.BundleProviderKey) return false;
        if (haveKeys && !string.Equals(left.RegistryPath, right.RegistryPath, StringComparison.OrdinalIgnoreCase)) return false;
        if (haveKeys || haveProducts) return true;

        if (left.UninstallPossible && right.UninstallPossible)
            return string.Equals(left.UninstallString, right.UninstallString, StringComparison.Ordinal);

        // Metadata similarity alone must not import executable actions or cleanup targets.
        return exactMatch || (!left.UninstallPossible && !right.UninstallPossible &&
            !left.IsRegistered && !right.IsRegistered);
    }

    // A merge can replace the location or command. Remove old keys before the copy.
    internal void Update(int index, bool add)
    {
        var entry = _entries[index];
        if (entry.Package != null) return;
        if (!string.IsNullOrEmpty(entry.InstallLocation))
            Change(_locations, PathTools.NormalizePath(entry.InstallLocation));
        if (!string.IsNullOrEmpty(entry.UninstallString))
            Change(_commands, PathTools.NormalizePath(entry.UninstallString));
        if (!_includeParents) return;
        foreach (var parent in UninstallerParents(entry)) Change(_uninstallerParents, parent);

        void Change(Dictionary<string, SortedSet<int>> keys, string key)
        {
            if (!keys.TryGetValue(key, out var indices))
                keys.Add(key, indices = []);
            if (add) indices.Add(index);
            else if (indices.Remove(index) && indices.Count == 0) keys.Remove(key);
        }
    }

    // A command-line argument or a sibling with a common prefix is not an installation.
    internal static IEnumerable<string> UninstallerParents(ApplicationUninstallerEntry entry)
    {
        var path = DirectoryKey(entry.UninstallerLocation);
        // A UNC share root need not end in a separator. Neither it nor a drive
        // root can identify an individual installation.
        while (path != null && Path.GetDirectoryName(path) is { } parent)
        {
            yield return path;
            path = parent;
        }
    }

    internal static string? DirectoryKey(string? path)
    {
        var normalized = PathTools.NormalizeFilesystemPathForComparison(path)?.Replace('/', Path.DirectorySeparatorChar);
        return normalized != null && Path.IsPathFullyQualified(normalized) && Path.GetDirectoryName(normalized) != null
            ? normalized : null;
    }
}
