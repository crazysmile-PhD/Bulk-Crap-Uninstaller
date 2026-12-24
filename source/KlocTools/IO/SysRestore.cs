#nullable enable
using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;

namespace Klocman.IO;

// Leave Windows' protection settings and restore-point frequency alone. In particular,
// an empty list of older restore points says nothing about whether a first point can be made.
internal static class SysRestore
{
    private const int BeginSystemChange = 100;
    private const int EndSystemChange = 101;
    private const int ApplicationUninstall = 1;
    private static readonly string Provider = Path.Combine(Environment.SystemDirectory, "srclient.dll");

    internal static bool SysRestoreAvailable() => File.Exists(Provider);

    internal static long StartRestore(string description)
    {
        var result = SetPoint(BeginSystemChange, 0, description.Length > 255 ? description[..255] : description);
        if (result <= 0) throw new IOException("Windows did not return a restore point number.");
        return result;
    }

    internal static void EndRestore(long sequence) => SetPoint(EndSystemChange, sequence, string.Empty);

    private static long SetPoint(int operation, long sequence, string description)
    {
        var info = new RestorePoint
        {
            Operation = operation, Kind = ApplicationUninstall, Sequence = sequence, Description = description
        };
        var succeeded = SRSetRestorePointW(ref info, out var result);
        if (result.Status != 0) throw new Win32Exception(result.Status);
        if (!succeeded) throw new IOException("Windows could not update the restore point.");
        return result.Sequence;
    }

    [DllImport("srclient.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SRSetRestorePointW(ref RestorePoint info, out RestoreStatus status);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct RestorePoint
    {
        internal int Operation;
        internal int Kind;
        internal long Sequence;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] internal string Description;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RestoreStatus
    {
        internal int Status;
        internal long Sequence;
    }
}
