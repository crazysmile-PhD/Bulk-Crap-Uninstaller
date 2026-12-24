using System;
using System.Collections.Concurrent;
using System.IO;
using System.IO.Enumeration;
using System.Threading;

namespace Klocman;

// Shared by discovery and the folder picker. Never retain a size across scans.
internal sealed class DirectorySizeCache(CancellationToken cancellationToken)
{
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
            return _sizes.GetOrAdd(full, static (folder, token) =>
                new Lazy<long?>(() => Measure(folder, token)), cancellationToken).Value;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or OverflowException)
        {
            // A partial total is not an estimate for the entire folder.
            return null;
        }
    }

    private static long? Measure(string folder, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (FileSystemGuard.HasLink(folder)) return null;

        // The directory enumeration already provides file lengths. Avoid allocating
        // a path, FileInfo and a separate metadata request for every file.
        var sizes = new FileSystemEnumerable<long>(folder,
            static (ref FileSystemEntry file) => file.IsDirectory ? 0 : file.Length,
            FileSystemGuard.ScanOptions(SearchOption.AllDirectories));
        var bytes = 0L;
        foreach (var length in sizes)
        {
            token.ThrowIfCancellationRequested();
            bytes = checked(bytes + length);
        }
        return bytes;
    }
}
