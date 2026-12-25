#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using BulkCrapUninstaller.Functions;
using BulkCrapUninstaller.Functions.ApplicationList;
using BulkCrapUninstaller.Properties;
using Klocman;
using Klocman.Tools;
using UninstallTools;

namespace BulkCrapUninstaller.Forms;

// This check is advisory. A loaded module is never authority to terminate a process.
internal static class RunningApplications
{
    private static readonly ComponentResourceManager Captions = new(typeof(RunningApplications));
    private static string Caption(string name) => Captions.GetString(name, CultureInfo.CurrentUICulture) ?? name;

    internal readonly record struct Instance(int Id, DateTime Started, string Name)
    {
        internal static Instance Capture(Process process) =>
            new(process.Id, process.StartTime.ToUniversalTime(), process.ProcessName);

        internal bool IsRunning()
        {
            try
            {
                using var process = Process.GetProcessById(Id);
                return !process.HasExited && process.StartTime.ToUniversalTime() == Started;
            }
            catch (ArgumentException) { return false; }
            catch (InvalidOperationException) { return false; }
            catch (Win32Exception) { return true; } // Inaccessible is not the same as closed.
        }
    }

    internal static Instance[] Find(IEnumerable<ApplicationUninstallerEntry> entries, bool skipSteam, CancellationToken token) =>
        Find(entries.SelectMany(e => new[] { e.InstallLocation, e.UninstallerLocation }).OfType<string>(), skipSteam, token);

    internal static Instance[] Find(IEnumerable<string> filters, bool skipSteam, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var roots = UninstallToolsGlobalConfig.CaptureProgramFileRoots(
            DesktopDiscoverySettings.CustomProgramFiles(Settings.Default));
        var paths = new ProcessPathFilter(filters, roots);
        if (paths.IsEmpty) return [];

        var matches = new List<Instance>();
        var processes = Process.GetProcesses();
        try
        {
            foreach (var process in processes)
            {
                token.ThrowIfCancellationRequested();
                if (process.Id == Environment.ProcessId) continue;
                try
                {
                    if (skipSteam && process.ProcessName.Equals("steam", StringComparison.OrdinalIgnoreCase)) continue;
                    var main = process.MainModule?.FileName;
                    if (string.IsNullOrEmpty(main) ||
                        PathTools.IsFilesystemPathInsideBasePath(Environment.SystemDirectory, main, true)) continue;
                    if (paths.Matches(main) || process.Modules.Cast<ProcessModule>().Any(m => paths.Matches(m.FileName)))
                        matches.Add(Instance.Capture(process));
                }
                catch (Exception ex) when (ExternalFailure.Deployment(ex))
                {
                    // Processes can exit or deny access during enumeration.
                }
            }
        }
        finally
        {
            foreach (var process in processes) process.Dispose();
        }
        return [.. matches.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(p => p.Id)];
    }

    internal static bool Confirm(Form? owner, Instance[] instances)
    {
        var running = instances.Where(p => p.IsRunning()).ToList();
        if (running.Count == 0) return true;
        if (owner is { IsDisposed: true } or { Disposing: true }) return false;

        var page = CreatePage(running);
        var proceed = page.Buttons[0];
        using var timer = new System.Windows.Forms.Timer { Interval = 800 };
        page.Created += (_, _) => timer.Start();
        page.Destroyed += (_, _) => timer.Stop();
        timer.Tick += (_, _) =>
        {
            if (running.RemoveAll(p => !p.IsRunning()) == 0) return;
            if (running.Count == 0)
            {
                timer.Stop();
                proceed.PerformClick();
            }
            else page.Text = Description(running);
        };
        var result = owner is { Visible: true }
            ? TaskDialog.ShowDialog(owner, page, TaskDialogStartupLocation.CenterOwner)
            : TaskDialog.ShowDialog(page, TaskDialogStartupLocation.CenterScreen);
        return result == proceed;
    }

    internal static TaskDialogPage CreatePage(List<Instance> running)
    {
        var cancel = TaskDialogButton.Cancel;
        return new TaskDialogPage
        {
            Caption = Application.ProductName ?? string.Empty,
            Heading = Caption("Heading"),
            Text = Description(running),
            Icon = TaskDialogIcon.Warning,
            AllowCancel = true,
            EnableLinks = false,
            Buttons = { new TaskDialogButton(Caption("Continue")), cancel },
            DefaultButton = cancel
        };
    }

    private static string Description(List<Instance> running)
    {
        const int visible = 8;
        var lines = running.Take(visible).Select(p => $"{p.Name}  (PID {p.Id})");
        var more = running.Count > visible ? $"{Environment.NewLine}+ {running.Count - visible}" : string.Empty;
        return Caption("Details") + Environment.NewLine + Environment.NewLine + string.Join(Environment.NewLine, lines) + more;
    }
}
