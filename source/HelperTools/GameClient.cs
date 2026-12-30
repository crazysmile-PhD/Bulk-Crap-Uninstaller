using System;
using System.Buffers;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;

#nullable enable

namespace Klocman;

internal static class GameClient
{
    private static readonly SearchValues<char> InvalidNameChars = SearchValues.Create(Path.GetInvalidFileNameChars());

    internal const int UnconfirmedExitCode = 0x40002001;

    internal static bool IsSingleDirectoryName([NotNullWhen(true)] string? name) =>
        !string.IsNullOrWhiteSpace(name) && name is not "." and not ".." &&
        name == name.Trim() && !name.EndsWith('.', StringComparison.Ordinal) &&
        !name.AsSpan().ContainsAny(InvalidNameChars);

    // Steam hands off by App ID. A stale manifest may survive a move between libraries.
    internal static IEnumerable<(T Item, bool Conflict)> UniqueSteamApps<T>(IEnumerable<T> records,
        Func<T, int> appId, Func<T, string?> directory)
    {
        foreach (var group in records.GroupBy(appId))
        {
            var first = group.First();
            if (group.Count() == 1)
            {
                yield return (first, false);
                continue;
            }

            var installed = group.Where(item => Directory.Exists(directory(item)))
                .DistinctBy(item => Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory(item)!)),
                    StringComparer.OrdinalIgnoreCase)
                .Take(2).ToArray();
            yield return installed.Length == 1 ? (installed[0], false) : (first, true);
        }
    }

    internal static void Launch(ProcessStartInfo request)
    {
        using var process = Process.Start(request);
    }
}
