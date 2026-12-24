#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using Klocman.Tools;

namespace BulkCrapUninstaller.Functions;

// A process can have hundreds of modules. Normalize each path once and probe
// only its ancestors, regardless of the number of applications in the batch.
internal sealed class ProcessPathFilter
{
    private readonly HashSet<string> _paths = new(StringComparer.OrdinalIgnoreCase);

    internal ProcessPathFilter(IEnumerable<string?> filters, IEnumerable<string?> protectedRoots)
    {
        foreach (var filter in filters)
        {
            if (filter == null) continue;
            var normalized = PathTools.NormalizeFilesystemPathForComparison(filter);
            if (normalized == null) continue;
            // Check the original root syntax before the comparison key strips UNC separators.
            var fullPath = Path.GetFullPath(filter.Trim().Trim('"'));
            if (Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(fullPath)) != null)
                _paths.Add(normalized);
        }

        foreach (var root in protectedRoots)
            if (PathTools.NormalizeFilesystemPathForComparison(root) is { } path)
                _paths.Remove(path);
    }

    internal bool IsEmpty => _paths.Count == 0;

    internal bool Matches(string filename)
    {
        var path = PathTools.NormalizeFilesystemPathForComparison(filename).AsSpan();
        var lookup = _paths.GetAlternateLookup<ReadOnlySpan<char>>();
        while (!path.IsEmpty)
        {
            if (lookup.Contains(path)) return true;
            var separator = path.LastIndexOf('/');
            if (separator < 0) break;
            path = path[..separator];
        }
        return false;
    }
}
