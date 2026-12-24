#nullable enable
using System;
using System.Collections.Generic;
using Klocman.Tools;

namespace UninstallTools.Junk.Finders;

// Both registry entries and shell links point at files. Sort once after
// discovery, then visit only the files below each application's directory.
internal sealed class TargetFileIndex<T>
{
    private readonly List<(string File, T Record)> _entries = [];
    private bool _sorted;

    internal void Clear() => _entries.Clear();

    internal void Add(string path, T record)
    {
        if (PathTools.NormalizeFilesystemPathForComparison(path) is not { } file) return;
        _entries.Add((file, record));
        _sorted = false;
    }

    internal IEnumerable<T> Below(string? location)
    {
        var directory = PathTools.NormalizeFilesystemPathForComparison(location);
        if (directory == null || directory.Length <= 2) yield break;
        if (!_sorted)
        {
            _entries.Sort(static (a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.File, b.File));
            _sorted = true;
        }
        var prefix = directory + "/";
        int low = 0, high = _entries.Count;
        while (low < high)
        {
            var middle = low + (high - low) / 2;
            if (StringComparer.OrdinalIgnoreCase.Compare(_entries[middle].File, prefix) < 0) low = middle + 1;
            else high = middle;
        }
        for (var index = low; index < _entries.Count; index++)
        {
            var (file, record) = _entries[index];
            if (!file.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) yield break;
            yield return record;
        }
    }
}
