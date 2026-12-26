#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using UninstallTools.Junk.Containers;

namespace UninstallTools.Junk;

public static class CleanupSelection
{
    // A checked parent would implicitly remove an unchecked descendant. Leave
    // those parents up to the user too, including overlaps in a batch.
    internal static HashSet<IJunkResult> Recommended(IReadOnlyList<IJunkResult> candidates)
    {
        var selected = new HashSet<IJunkResult>(ReferenceEqualityComparer.Instance);
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var values = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in candidates)
        {
            if (item.Confidence.Recommended)
            {
                selected.Add(item);
                continue;
            }
            if (item is FileSystemJunk file)
            {
                for (var path = Path.TrimEndingDirectorySeparator(file.ReviewedPath);
                     !string.IsNullOrEmpty(path) && paths.Add(path); path = Path.GetDirectoryName(path)) { }
            }
            else if (item is RegistryKeyJunk key)
            {
                if (key is RegistryValueJunk value) values.Add(ValueId(value));
                for (var path = key.FullRegKeyPath; !string.IsNullOrEmpty(path) && keys.Add(path);
                     path = RegistryKeyJunk.ParentOf(path)) { }
            }
        }
        selected.RemoveWhere(item => item switch
        {
            FileSystemJunk file => paths.Contains(Path.TrimEndingDirectorySeparator(file.ReviewedPath)),
            RegistryValueJunk value => values.Contains(ValueId(value)),
            RegistryKeyJunk key => keys.Contains(key.FullRegKeyPath),
            _ => false
        });
        return selected;
    }

    public static bool HasConflict(IReadOnlyList<IJunkResult> candidates, IReadOnlyList<IJunkResult> selected) =>
        FindConflict(candidates, selected) != null;

    public static (IJunkResult Parent, IJunkResult Unchecked)? FindConflict(
        IReadOnlyList<IJunkResult> candidates, IReadOnlyList<IJunkResult> selected)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(selected);
        Group(candidates, selected, out var conflict);
        return conflict;
    }

    internal static Dictionary<IJunkResult, List<IJunkResult>>? Group(
        IReadOnlyList<IJunkResult> candidates, IReadOnlyList<IJunkResult> selected) =>
        Group(candidates, selected, out _);

    private static Dictionary<IJunkResult, List<IJunkResult>>? Group(
        IReadOnlyList<IJunkResult> candidates, IReadOnlyList<IJunkResult> selected,
        out (IJunkResult Parent, IJunkResult Unchecked)? conflict)
    {
        conflict = null;
        var checkedItems = new HashSet<IJunkResult>(selected, ReferenceEqualityComparer.Instance);
        var groups = new Dictionary<IJunkResult, List<IJunkResult>>(ReferenceEqualityComparer.Instance);
        var paths = new Dictionary<string, FileSystemJunk>(StringComparer.OrdinalIgnoreCase);
        var keys = new Dictionary<string, RegistryKeyJunk>(StringComparer.OrdinalIgnoreCase);
        var values = new Dictionary<string, RegistryValueJunk>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in selected)
        {
            switch (item)
            {
                case FileSystemJunk file: paths.TryAdd(Path.TrimEndingDirectorySeparator(file.ReviewedPath), file); break;
                case RegistryValueJunk value: values.TryAdd(ValueId(value), value); break;
                case RegistryKeyJunk key: keys.TryAdd(key.FullRegKeyPath, key); break;
            }
        }

        foreach (var item in candidates)
        {
            var owner = Owner(item);
            if (owner == null) continue;
            if (!checkedItems.Contains(item))
            {
                conflict = (owner, item);
                return null;
            }
            if (!groups.TryGetValue(owner, out var group)) groups.Add(owner, group = []);
            group.Add(item);
        }
        return groups;

        IJunkResult? Owner(IJunkResult item)
        {
            IJunkResult? owner = checkedItems.Contains(item) ? item : null;
            if (item is FileSystemJunk file)
            {
                for (var path = Path.TrimEndingDirectorySeparator(file.ReviewedPath); !string.IsNullOrEmpty(path); path = Path.GetDirectoryName(path))
                    if (paths.TryGetValue(path, out var parent) && FileSystemJunk.Covers(parent, file))
                        owner = parent;
            }
            else if (item is RegistryKeyJunk key)
            {
                if (key is RegistryValueJunk value && values.TryGetValue(ValueId(value), out var sameValue))
                    owner = sameValue;
                for (var path = key.FullRegKeyPath; !string.IsNullOrEmpty(path); path = RegistryKeyJunk.ParentOf(path))
                    if (keys.TryGetValue(path, out var parent)) owner = parent;
            }
            return owner;
        }

    }

    private static string ValueId(RegistryValueJunk value) => value.FullRegKeyPath + '\0' + value.ValueName;
}
