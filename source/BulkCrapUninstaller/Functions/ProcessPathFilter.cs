#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using Klocman.Tools;

namespace BulkCrapUninstaller.Functions;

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
            var fullPath = Path.GetFullPath(filter.Trim().Trim('"'));
            if (Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(fullPath)) != null)
                _paths.Add(normalized);
        }

        foreach (var root in protectedRoots)
            if (PathTools.NormalizeFilesystemPathForComparison(root) is { } path)
                _paths.Remove(path);
    }

    internal bool IsEmpty => _paths.Count == 0;

    internal bool Matches(string filename) => PathTools.MatchesAnyAncestor(_paths, filename);
}
