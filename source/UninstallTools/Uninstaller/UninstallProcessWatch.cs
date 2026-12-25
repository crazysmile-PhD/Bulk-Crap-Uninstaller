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
    private readonly HashSet<int> _known = [launcher.Id];

    internal static HashSet<int> CaptureRunningIds() => [.. ProcessSnapshot.Capture().ProcessIds];

    internal bool Refresh(bool vendor, string? installLocation)
    {
        var snapshot = vendor ? null : ProcessSnapshot.Capture();
        if (snapshot != null)
        {
            var count = _processes.Count;
            for (var i = 0; i < count; i++)
                foreach (var child in snapshot.ChildrenOf(_processes[i], _known))
                {
                    _known.Add(child.Id);
                    _processes.Add(child);
                }
        }

        for (var i = _processes.Count - 1; i >= 0; i--)
        {
            var process = _processes[i];
            try
            {
                if (!existing.Contains(process.Id) && !process.HasExited &&
                    !ignoredNames.Contains(process.ProcessName)) continue;
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { }

            _known.Remove(process.Id);
            _processes.RemoveAt(i);
            if (!ReferenceEquals(process, launcher)) process.Dispose();
        }
        if (_processes.Count > 0) return true;
        if (snapshot == null || string.IsNullOrEmpty(installLocation)) return false;

        // Some uninstallers hand off to a separate process in the installation directory.
        // Only inspect new IDs in this snapshot. A directory match is never proof of ownership.
        foreach (var id in snapshot.ProcessIds)
        {
            if (existing.Contains(id) || id == launcher.Id) continue;
            Process? process = null;
            try
            {
                process = Process.GetProcessById(id);
                if (!process.HasExited && !ignoredNames.Contains(process.ProcessName) &&
                    process.MainModule?.FileName is { } file && BulkUninstallEntry.IsInstalledExecutable(installLocation, file))
                {
                    _known.Add(id);
                    _processes.Add(process);
                    process = null;
                }
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or ArgumentException) { }
            finally { process?.Dispose(); }
        }
        return _processes.Count > 0;
    }

    internal bool WaitForExit(int milliseconds) => _processes[0].WaitForExit(milliseconds);

    public void Dispose()
    {
        foreach (var process in _processes)
            if (!ReferenceEquals(process, launcher)) process.Dispose();
        _processes.Clear();
    }
}
