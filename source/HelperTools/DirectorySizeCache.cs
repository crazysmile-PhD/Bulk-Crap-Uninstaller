using System;
using System.Collections.Concurrent;
using System.IO;
using System.IO.Enumeration;
using System.Threading;

namespace Klocman;

internal sealed class DirectorySizeCache(CancellationToken cancellationToken, ScanBudget? limit = null)
{
    private readonly ScanBudget _budget = limit ?? ScanBudget.FileTree();
    private readonly ConcurrentDictionary<string, Lazy<long?>> _sizes = new(StringComparer.OrdinalIgnoreCase);

    internal long? GetBytes(string path)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) ||
            !char.IsAsciiLetter(path[0]) || path[1] != ':') return null;
        try
        {
            var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            if (Path.GetDirectoryName(full) == null) return null;
            return _sizes.GetOrAdd(full, static (folder, cache) =>
                new Lazy<long?>(() => cache.Measure(folder)), this).Value;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or OverflowException)
        {
            return null;
        }
    }

    private long? Measure(string folder)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_budget.Exhausted || FileSystemGuard.HasLink(folder)) return null;

        var sizes = FileSystemGuard.Files(folder, true, _budget,
            static (ref FileSystemEntry file) => file.Length, cancellationToken);
        var bytes = 0L;
        foreach (var length in sizes) bytes = checked(bytes + length);
        return bytes;
    }
}
