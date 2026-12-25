#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Enumeration;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using Klocman;
using Microsoft.Win32.SafeHandles;

namespace BulkCrapUninstaller.Forms;

internal static class FileLockOwners
{
    internal static RunningApplications.Instance[] Find(IEnumerable<string> filters, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var files = LockedFiles(filters, token);
        if (files.Length == 0 || RmStartSession(out var session, 0, new char[33]) != 0) return [];
        try
        {
            token.ThrowIfCancellationRequested();
            if (RmRegisterResources(session, files.Length, files, 0, 0, 0, 0) != 0) return [];
            var owners = new Owner[16];
            const int moreData = 234;
            for (var attempt = 0; attempt < 3; attempt++)
            {
                token.ThrowIfCancellationRequested();
                var count = owners.Length;
                var status = RmGetList(session, out var needed, ref count, owners, out _);
                token.ThrowIfCancellationRequested();
                if (status == 0) return Identify(owners.AsSpan(0, count), token);
                if (status != moreData || needed <= owners.Length || needed > 4096) break;
                owners = new Owner[needed];
            }
            return [];
        }
        finally { _ = RmEndSession(session); }
    }

    private static string[] LockedFiles(IEnumerable<string> filters, CancellationToken token)
    {
        var locked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var budget = new ScanBudget(4096, 4 * 1024 * 1024);
        const int maxLocks = 256;
        foreach (var path in filters.Select(Path.TrimEndingDirectorySeparator).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            token.ThrowIfCancellationRequested();
            if (budget.Exhausted || locked.Count >= maxLocks) break;
            try
            {
                if (!RemovalLocations.Default.CanInspect(path, directory: false) || FileSystemGuard.HasLink(path)) continue;
                var attributes = File.GetAttributes(path);
                if ((attributes & (FileAttributes.System | FileAttributes.ReparsePoint)) != 0) continue;
                if ((attributes & FileAttributes.Directory) == 0)
                {
                    budget.Count(2L * path.Length);
                    if (BlocksDeletion(path)) locked.Add(path);
                    continue;
                }
                if (!RemovalLocations.Default.CanInspect(path, directory: true) || !FileSystemGuard.IsCanonicalPath(path)) continue;
                foreach (var file in FileSystemGuard.Files(path, true, budget,
                             static (ref FileSystemEntry entry) => entry.ToFullPath(), token))
                {
                    if (!BlocksDeletion(file) || FileSystemGuard.HasLink(file)) continue;
                    locked.Add(file);
                    if (locked.Count >= maxLocks) break;
                }
            }
            catch (Exception ex) when (ExternalFailure.Path(ex)) { Trace.WriteLine(ex); }
        }
        return [.. locked];
    }

    private static bool BlocksDeletion(string file)
    {
        const uint deleteAccess = 0x00010000, openExisting = 3, openReparsePoint = 0x00200000;
        using var probe = CreateFileW(file, deleteAccess, FileShare.ReadWrite | FileShare.Delete,
            IntPtr.Zero, openExisting, openReparsePoint, IntPtr.Zero);
        return probe.IsInvalid && Marshal.GetLastPInvokeError() is 32 or 33 or 1224;
    }

    private static RunningApplications.Instance[] Identify(ReadOnlySpan<Owner> owners, CancellationToken token)
    {
        var matches = new HashSet<RunningApplications.Instance>();
        using var current = Process.GetCurrentProcess();
        foreach (ref readonly var owner in owners)
        {
            token.ThrowIfCancellationRequested();
            if (owner.ProcessId <= 4 || owner.ProcessId == Environment.ProcessId ||
                owner.ApplicationType is not (AppType.Unknown or AppType.MainWindow or AppType.OtherWindow or AppType.Console) ||
                owner.SessionId != current.SessionId) continue;
            try
            {
                using var process = Process.GetProcessById(owner.ProcessId);
                var instance = RunningApplications.Instance.Capture(process);
                if (instance.Started.ToFileTimeUtc() == owner.Started && !process.HasExited) matches.Add(instance);
            }
            catch (Exception ex) when (ExternalFailure.Deployment(ex)) { Trace.WriteLine(ex); }
        }
        return [.. matches];
    }

    private enum AppType { Unknown = 0, MainWindow = 1, OtherWindow = 2, Console = 5 }

    [InlineArray(256 + 64)]
    private struct NameBuffers
    {
        private ushort _first;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct Owner
    {
        internal int ProcessId;
        internal long Started;
        internal NameBuffers Names;
        internal AppType ApplicationType;
        internal int Status, SessionId, Restartable;
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("kernel32.dll", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, FileShare share, IntPtr security,
        uint disposition, uint flags, IntPtr template);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("rstrtmgr.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int RmStartSession(out uint session, uint flags, [Out] char[] key);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("rstrtmgr.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int RmRegisterResources(uint session, int count, string[] files, int appCount, nint apps,
        int serviceCount, nint services);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("rstrtmgr.dll", ExactSpelling = true)]
    private static extern int RmGetList(uint session, out int needed, ref int count, [Out] Owner[] owners, out uint reasons);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("rstrtmgr.dll", ExactSpelling = true)]
    private static extern int RmEndSession(uint session);
}
