#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using BulkCrapUninstaller.Functions;
using BulkCrapUninstaller.Functions.ApplicationList;
using BulkCrapUninstaller.Properties;
using Klocman;
using Klocman.Forms;
using Klocman.Forms.Tools;
using Klocman.Tools;
using UninstallTools;
using UninstallTools.Junk;

namespace BulkCrapUninstaller.Forms;

internal static class RunningApplications
{
    private static readonly ComponentResourceManager Captions = new(typeof(RunningApplications));
    private static string Caption(string name) => Captions.GetString(name, CultureInfo.CurrentUICulture) ?? name;

    internal readonly record struct Instance(int Id, DateTime Started, string Name)
    {
        internal static Instance Capture(Process process) =>
            new(process.Id, process.StartTime.ToUniversalTime(), process.ProcessName);

        internal string Label => $"{Name}  (PID {Id})";
        internal bool WarningOnly { get; init; }
        internal bool CanForceClose() => ProcessTermination.Check(this, terminate: false);
        internal bool TryForceClose() => ProcessTermination.Check(this, terminate: true);

        internal bool IsRunning()
        {
            try
            {
                using var process = Process.GetProcessById(Id);
                return !process.HasExited && process.StartTime.ToUniversalTime() == Started;
            }
            catch (ArgumentException) { return false; }
            catch (InvalidOperationException) { return false; }
            catch (Win32Exception) { return true; }
        }
    }

    internal static Instance[] Find(IReadOnlyCollection<ApplicationUninstallerEntry> entries,
        IEnumerable<ApplicationUninstallerEntry> inventory, bool skipSteam, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var owners = new CleanupOwnership(inventory);
        var warnings = entries.SelectMany(app => new[] { app.InstallLocation, app.UninstallerLocation }).OfType<string>();
        return Find(entries.SelectMany(Targets), warnings, skipSteam, token);

        IEnumerable<string> Targets(ApplicationUninstallerEntry app)
        {
            if (app.IsProtected || app.SystemComponent) yield break;
            if (app.ConfirmedInstallLocation is { } folder && owners.HasExclusiveFolder(app))
            {
                yield return folder;
                yield break;
            }
            foreach (var path in (app.SortedExecutables ?? []).Append(app.UninstallerFullFilename))
                if (path != null && path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(path))
                    yield return path;
        }
    }

    internal static Instance[] Find(IEnumerable<string> filters, bool skipSteam, CancellationToken token) =>
        Find(filters, [], skipSteam, token);

    private static Instance[] Find(IEnumerable<string> filters, IEnumerable<string> warningPaths,
        bool skipSteam, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var roots = UninstallToolsGlobalConfig.CaptureProgramFileRoots(
            DesktopDiscoverySettings.CustomProgramFiles(Settings.Default));
        var locations = new RemovalLocations(roots);
        var targets = filters.Where(path => locations.CanInspect(path, directory: true))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var paths = new ProcessPathFilter(targets, roots);
        var warnings = new ProcessPathFilter(warningPaths.Where(path => locations.CanInspect(path, directory: true)), roots);
        if (paths.IsEmpty && warnings.IsEmpty) return [];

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
                    if (Matches(paths))
                        matches.Add(Instance.Capture(process));
                    else if (Matches(warnings))
                        matches.Add(Instance.Capture(process) with { WarningOnly = true });

                    bool Matches(ProcessPathFilter filter) => !filter.IsEmpty && (filter.Matches(main) ||
                        process.Modules.Cast<ProcessModule>().Any(m => filter.Matches(m.FileName)));
                }
                catch (Exception ex) when (ExternalFailure.Deployment(ex))
                {
                }
            }
        }
        finally
        {
            foreach (var process in processes) process.Dispose();
        }
        matches.AddRange(FileLockOwners.Find(targets, token).Where(p => p.Id != Environment.ProcessId &&
            !(skipSteam && p.Name.Equals("steam", StringComparison.OrdinalIgnoreCase))));
        return [.. matches.OrderBy(p => p.WarningOnly).DistinctBy(p => (p.Id, p.Started))
            .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(p => p.Id)];
    }

    internal static bool Confirm(Form? owner, Instance[] instances)
    {
        var running = instances.ToList();
        while (true)
        {
            running.RemoveAll(p => !p.IsRunning());
            if (running.Count == 0) return true;
            if (owner is { IsDisposed: true } or { Disposing: true }) return false;
            switch (WaitForApps(owner, running))
            {
                case Choice.Continue: return true;
                case Choice.Choose:
                    if (!ReviewAndClose(owner, running)) return false;
                    break;
                default: return false;
            }
        }
    }

    private enum Choice { Cancel, Continue, Choose }

    private static Choice WaitForApps(Form? owner, List<Instance> running)
    {
        var page = CreatePage(running);
        var proceed = page.Buttons[0];
        var choose = page.Buttons.Count == 3 ? page.Buttons[1] : null;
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
        if (result == proceed) return Choice.Continue;
        return result == choose ? Choice.Choose : Choice.Cancel;
    }

    internal static TaskDialogPage CreatePage(List<Instance> running)
    {
        var cancel = TaskDialogButton.Cancel;
        var page = new TaskDialogPage
        {
            Caption = Application.ProductName ?? string.Empty,
            Heading = Caption("Heading"),
            Text = Description(running),
            Icon = TaskDialogIcon.Warning,
            AllowCancel = true,
            EnableLinks = false,
            Buttons = { new TaskDialogButton(Caption("Continue")) },
            DefaultButton = cancel
        };
        if (running.Any(p => p.CanForceClose())) page.Buttons.Add(new TaskDialogButton(Caption("Choose")));
        page.Buttons.Add(cancel);
        return page;
    }

    private static string Description(List<Instance> running)
    {
        const int visible = 8;
        var lines = running.Take(visible).Select(p => p.Label);
        var more = running.Count > visible ? $"{Environment.NewLine}+ {running.Count - visible}" : string.Empty;
        return Caption("Details") + Environment.NewLine + Environment.NewLine + string.Join(Environment.NewLine, lines) + more;
    }

    private static bool ReviewAndClose(Form? owner, List<Instance> running)
    {
        using var review = new ForceCloseDialog(running);
        if (!review.HasChoices) return true;
        if (review.ShowDialog(owner is { Visible: true } ? owner : null) != DialogResult.OK) return false;
        var selection = review.Selection;
        if (selection.Length == 0) return false;
        var error = LoadingDialog.ShowDialog(owner, Caption("Closing"), controller =>
        {
            for (var index = 0; index < selection.Length; index++)
            {
                controller.CancellationToken.ThrowIfCancellationRequested();
                var app = selection[index];
                controller.Report(index, selection.Length, app.Label);
                if (!app.TryForceClose() && app.IsRunning())
                    throw new InvalidOperationException(Caption("Failed") + Environment.NewLine + app.Label);
            }
        });
        if (error == null) return true;
        if (error is not OperationCanceledException) PremadeDialogs.GenericError(error.Message);
        return false;
    }

    internal sealed class ForceCloseDialog : Form
    {
        private readonly Instance[] _eligible;
        private readonly CheckedListBox _list = new()
        {
            Dock = DockStyle.Fill, CheckOnClick = true, IntegralHeight = false, HorizontalScrollbar = true,
            AccessibleName = Caption("Choose")
        };

        internal bool HasChoices => _eligible.Length != 0;
        internal Instance[] Selection => [.. _list.CheckedIndices.Cast<int>().Select(i => _eligible[i])];

        protected override void Dispose(bool disposing)
        {
            if (disposing) _list.Dispose();
            base.Dispose(disposing);
        }

        internal ForceCloseDialog(IEnumerable<Instance> running)
        {
            _eligible = [.. running.Where(p => p.CanForceClose())];
            SuspendLayout();
            Text = Caption("Choose");
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = MinimizeBox = false;
            MinimumSize = new Size(450, 300);
            ClientSize = new Size(540, 334);
            Padding = new Padding(16);
            var warning = new Label
            {
                Text = Caption("Warning"), Dock = DockStyle.Top, AutoSize = true, UseMnemonic = false,
                Padding = new Padding(0, 0, 0, 12)
            };
            void WrapWarning() => warning.MaximumSize = new Size(Math.Max(1, ClientSize.Width - Padding.Horizontal), 0);
            WrapWarning();
            ClientSizeChanged += (_, _) => WrapWarning();
            var actions = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, AutoSize = true,
                Padding = new Padding(0, 10, 0, 0)
            };
            var cancel = DialogLayout.ActionButton(Buttons.ButtonCancel);
            cancel.DialogResult = DialogResult.Cancel;
            var close = DialogLayout.ActionButton(Caption("Force"));
            close.DialogResult = DialogResult.OK;
            close.Enabled = false;
            actions.Controls.Add(cancel);
            actions.Controls.Add(close);
            foreach (var app in _eligible) _list.Items.Add(app.Label, false);
            _list.ItemCheck += (_, e) => close.Enabled = e.NewValue == CheckState.Checked || _list.CheckedItems.Count > 1;
            Controls.Add(_list);
            Controls.Add(actions);
            Controls.Add(warning);
            CancelButton = cancel;
            ActiveControl = cancel;
            ResumeLayout(true);
        }
    }
}
