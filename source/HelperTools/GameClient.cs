using System;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO;

#nullable enable

namespace Klocman;

// Shared by both sides of the Steam and Oculus handoff.
internal static class GameClient
{
    // Opening the vendor's UI does not establish that the user removed a game.
    internal const int UnconfirmedExitCode = 0x40002001;

    internal static bool IsSingleDirectoryName([NotNullWhen(true)] string? name) =>
        !string.IsNullOrWhiteSpace(name) && name is not "." and not ".." &&
        name == name.Trim() && !name.EndsWith('.', StringComparison.Ordinal) &&
        name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;

    internal static void Launch(ProcessStartInfo request)
    {
        using var process = Process.Start(request);
    }
}
