#nullable enable
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Klocman;
using Microsoft.Win32.SafeHandles;

namespace BulkCrapUninstaller.Forms;

internal static class ProcessTermination
{
    internal static bool Check(RunningApplications.Instance target, bool terminate)
    {
        if (target.WarningOnly || target.Id <= 4 || target.Id == Environment.ProcessId) return false;
        try
        {
            using var current = Process.GetCurrentProcess();
            using var process = Process.GetProcessById(target.Id);
            var handle = process.SafeHandle;
            if (!GetProcessTimes(handle, out var started, out _, out _, out _) ||
                DateTime.FromFileTimeUtc(started) != target.Started ||
                process.SessionId == 0 || process.SessionId != current.SessionId ||
                process.MainModule?.FileName is not { } file ||
                !RemovalLocations.Default.CanInspect(file, directory: false) ||
                !Path.GetFileNameWithoutExtension(file).Equals(target.Name, StringComparison.OrdinalIgnoreCase) ||
                !SameUser(handle)) return false;

            var shell = GetShellWindow();
            if (shell != IntPtr.Zero && (GetWindowThreadProcessId(shell, out var shellId) == 0 || shellId == target.Id))
                return false;
            if (process.HasExited || !IsProcessCritical(handle, out var critical) || critical) return false;
            return !terminate || TerminateProcess(handle, 1) && process.WaitForExit(3000);
        }
        catch (Exception ex) when (ExternalFailure.Deployment(ex)) { return false; }
    }

    private static bool SameUser(SafeProcessHandle handle)
    {
        if (!OpenProcessToken(handle, TokenAccessLevels.Query, out var token)) return false;
        using (token)
        using (var caller = WindowsIdentity.GetCurrent())
        using (var owner = new WindowsIdentity(token.DangerousGetHandle()))
            return caller.User != null && caller.User == owner.User && !owner.IsSystem &&
                owner.Groups?.OfType<SecurityIdentifier>().Any(group => group.IsWellKnown(WellKnownSidType.ServiceSid)) == false;
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("kernel32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetProcessTimes(SafeProcessHandle process, out long created, out long exited,
        out long kernel, out long user);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("advapi32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenProcessToken(SafeProcessHandle process, TokenAccessLevels access, out SafeAccessTokenHandle token);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("kernel32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsProcessCritical(SafeProcessHandle process, [MarshalAs(UnmanagedType.Bool)] out bool critical);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("kernel32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool TerminateProcess(SafeProcessHandle process, int exitCode);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern IntPtr GetShellWindow();

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int GetWindowThreadProcessId(IntPtr window, out int id);
}
