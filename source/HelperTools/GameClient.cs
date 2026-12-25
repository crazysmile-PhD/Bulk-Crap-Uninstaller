using System;
using System.Buffers;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO;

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

    internal static void Launch(ProcessStartInfo request)
    {
        using var process = Process.Start(request);
    }
}
