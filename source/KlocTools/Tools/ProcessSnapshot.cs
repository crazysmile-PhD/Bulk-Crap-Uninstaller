#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Klocman.Tools;

// One system snapshot per polling interval, independent of the number of
// launchers. A parent ID alone can belong to a newer, unrelated process.
internal sealed class ProcessSnapshot
{
    private readonly Dictionary<int, int> _parents = [];

    private ProcessSnapshot() { }

    internal IEnumerable<int> ProcessIds => _parents.Keys;

    internal static ProcessSnapshot Capture()
    {
        const int processes = 2;
        const int noMoreFiles = 18;
        using var handle = CreateToolhelp32Snapshot(processes, 0);
        if (handle.IsInvalid) throw new Win32Exception(Marshal.GetLastPInvokeError());

        var snapshot = new ProcessSnapshot();
        var entry = new ProcessEntry { Size = Unsafe.SizeOf<ProcessEntry>() };
        if (!Process32FirstW(handle, ref entry)) throw new Win32Exception(Marshal.GetLastPInvokeError());
        do
        {
            snapshot._parents.Add(entry.Id, entry.ParentId);
        } while (Process32NextW(handle, ref entry));
        var error = Marshal.GetLastPInvokeError();
        if (error != noMoreFiles) throw new Win32Exception(error);
        return snapshot;
    }

    internal IEnumerable<Process> ChildrenOf(Process parent, HashSet<int>? known = null)
    {
        foreach (var (id, parentId) in _parents)
        {
            if (parentId != parent.Id || id == parentId || known?.Contains(id) == true) continue;
            var child = TryOpenChild(parent, id);
            if (child != null) yield return child;
        }
    }

    private static Process? TryOpenChild(Process parent, int id)
    {
        Process? candidate = null;
        try
        {
            candidate = Process.GetProcessById(id);
            var started = candidate.StartTime.ToUniversalTime();
            if (started >= parent.StartTime.ToUniversalTime() &&
                (!parent.HasExited || started <= parent.ExitTime.ToUniversalTime()) && !candidate.HasExited)
                return candidate;
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or Win32Exception)
        {
            // Protected processes and processes that have exited cannot be attributed.
        }
        candidate?.Dispose();
        return null;
    }

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern SafeFileHandle CreateToolhelp32Snapshot(int flags, int processId);

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Process32FirstW(SafeFileHandle snapshot, ref ProcessEntry entry);

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Process32NextW(SafeFileHandle snapshot, ref ProcessEntry entry);

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessEntry
    {
        internal int Size;
        internal int Usage;
        internal int Id;
        internal nuint Heap;
        internal int Module;
        internal int ThreadCount;
        internal int ParentId;
        internal int Priority;
        internal int Flags;
        internal FileNameBuffer FileName;
    }

    [InlineArray(260)]
    private struct FileNameBuffer
    {
        private ushort _first;
    }
}
