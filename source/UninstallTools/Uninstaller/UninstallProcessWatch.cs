#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using Klocman.Tools;

namespace UninstallTools.Uninstaller;

// The launcher belongs to the caller. Dispose every other Process handle when it
// leaves the watch, including duplicate child processes returned by later polls.
internal sealed class UninstallProcessWatch(Process launcher, HashSet<int> existing,
    HashSet<string> ignoredNames) : IDisposable
{
    private readonly List<Process> _processes = [launcher];
    internal IReadOnlyList<Process> Processes => _processes;
    internal bool ObservationOnly { get; private set; }

    internal static HashSet<int> CaptureRunningIds() => [.. ProcessSnapshot.Capture().ProcessIds];

    internal bool Refresh(bool vendor, string? installLocation)
    {
        if (!vendor)
        {
            var snapshot = ProcessSnapshot.Capture();
            var count = _processes.Count;
            var known = new HashSet<int>();
            foreach (var tracked in _processes) known.Add(tracked.Id);
            for (var i = 0; i < count; i++)
                _processes.AddRange(snapshot.ChildrenOf(_processes[i], known));
        }

        var seen = new HashSet<int>();
        _processes.RemoveAll(process =>
        {
            try
            {
                if (seen.Add(process.Id) && !existing.Contains(process.Id) &&
                    !process.HasExited && !ignoredNames.Contains(process.ProcessName)) return false;
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { }

            if (!ReferenceEquals(process, launcher)) process.Dispose();
            return true;
        });
        if (_processes.Count > 0) return true;
        if (vendor || string.IsNullOrEmpty(installLocation)) return false;

        // A directory match does not establish ownership. Neither automate nor
        // terminate these processes, even if the same directory is shared.
        ObservationOnly = true;
        foreach (var process in Process.GetProcesses())
        {
            try
            {
                if (!existing.Contains(process.Id) && !process.HasExited && !ignoredNames.Contains(process.ProcessName) &&
                    process.MainModule?.FileName is { } file && BulkUninstallEntry.IsInstalledExecutable(installLocation, file))
                {
                    _processes.Add(process);
                    continue;
                }
            }
            catch (SystemException) { /* Protected processes and processes that already exited. */ }
            process.Dispose();
        }
        return _processes.Count > 0;
    }

    internal bool WaitForLauncherExit(int milliseconds)
    {
        if (_processes.Count == 1 && ReferenceEquals(_processes[0], launcher))
            return launcher.WaitForExit(milliseconds);

        System.Threading.Thread.Sleep(milliseconds);
        return false;
    }

    public void Dispose()
    {
        foreach (var process in _processes)
            if (!ReferenceEquals(process, launcher)) process.Dispose();
        _processes.Clear();
    }
}
