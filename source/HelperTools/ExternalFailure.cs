using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;

namespace Klocman;

// Files, registry keys and installed packages may disappear or become inaccessible during a scan.
// Keep these filters narrow. Cancellation and programming errors must reach the caller.
internal static class ExternalFailure
{
    internal static bool Access(Exception error) =>
        error is IOException or UnauthorizedAccessException or SecurityException;

    internal static bool Path(Exception error) =>
        Access(error) || error is ArgumentException or NotSupportedException;

    internal static bool Windows(Exception error) =>
        Access(error) || error is Win32Exception or COMException;

    internal static bool Deployment(Exception error) =>
        Windows(error) || error is InvalidOperationException or ArgumentException or NotSupportedException;
}
