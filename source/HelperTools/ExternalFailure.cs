using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;

namespace Klocman;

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
