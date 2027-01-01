using System;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Klocman;
using Klocman.Forms;
using Klocman.Tools;
using Klocman.Forms.Tools;
using Klocman.Resources;
using UniversalUninstaller.Properties;

namespace UniversalUninstaller;

internal sealed class UninstallSelection : Form
{
    private readonly TargetList _items = new() { Dock = DockStyle.Fill, Margin = new Padding(0) };
    private readonly Label _summary = new() { Anchor = AnchorStyles.Left, AutoSize = true, UseMnemonic = false };
    private readonly TextBox _location = new()
    {
        Dock = DockStyle.Top, ReadOnly = true, TabStop = false,
        BackColor = SystemColors.Window, BorderStyle = BorderStyle.FixedSingle,
        AccessibleName = Klocman.Properties.Localisation.FileInfo_FullName
    };
    private readonly Button _remove = Command(Buttons.ButtonRemove);
    private readonly Button _cancel = Command(Buttons.ButtonCancel);
    private readonly string _target;
    private RemovalPlan? _plan;

    internal int ExitCode { get; private set; } = 1;

    internal UninstallSelection(DirectoryInfo target)
    {
        _target = target.FullName;
        var resources = new ComponentResourceManager(typeof(UninstallSelection));
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(560, 432);
        ClientSize = new Size(760, 570);
        Padding = new Padding(16);
        Text = string.Format(CultureInfo.CurrentCulture, CompositeFormat.Parse(Localisation.UninstallSelection_Title), target.Name);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var message = new Label
        {
            Dock = DockStyle.Fill, AutoSize = true, UseMnemonic = false, Margin = new Padding(0, 0, 0, 10),
            Text = resources.GetString("ReviewMessage", CultureInfo.CurrentUICulture)
        };
        _location.Margin = new Padding(0, 0, 0, 12);
        _location.Text = _target;
        _items.SelectionChanged += (_, _) => UpdateSummary();
        _remove.Enabled = false;
        _remove.Click += RemoveSelection;
        _cancel.DialogResult = DialogResult.Cancel;
        _cancel.Click += (_, _) => Close();
        AcceptButton = CancelButton = _cancel;
        var open = Command(CommonStrings.OpenInExplorer);
        open.Click += (_, _) => _items.OpenLocation();

        var actions = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 12, 0, 0), AutoSize = true, ColumnCount = 4, RowCount = 1 };
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (var i = 0; i < 3; i++) actions.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        actions.Controls.Add(_summary, 0, 0);
        actions.Controls.Add(open, 1, 0);
        actions.Controls.Add(_remove, 2, 0);
        actions.Controls.Add(_cancel, 3, 0);
        layout.Controls.Add(message, 0, 0);
        layout.Controls.Add(_location, 0, 1);
        layout.Controls.Add(_items, 0, 2);
        layout.Controls.Add(actions, 0, 3);
        Controls.Add(layout);
        try { Icon = DrawingTools.GetIconFromEntryExe(); }
        catch (Exception ex) when (ExternalFailure.Windows(ex) || ex is ArgumentException)
        {
            LogWriter.WriteExceptionToLog(ex);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            _items.Dispose();
            _location.Dispose();
            _summary.Dispose();
            _remove.Dispose();
            _cancel.Dispose();
        }
        base.Dispose(disposing);
    }

    private static Button Command(string caption) => new()
    {
        AutoSize = true, MinimumSize = new Size(112, 42), Text = caption, Margin = new Padding(8, 0, 0, 0),
        Padding = new Padding(8, 0, 8, 0), UseVisualStyleBackColor = true
    };

    private void UpdateSummary()
    {
        if (_plan == null) return;
        var root = _plan.Root;
        _summary.Text = $"{Buttons.ButtonRemove}  {root.SelectedCount:N0} / {root.Count:N0}   ·   {TargetList.FormatSize(root.SelectedBytes)}";
        _remove.Enabled = _plan.HasSelection;
        _location.Text = _items.CurrentPath ?? _target;
        _location.SelectionStart = _location.TextLength;
        _location.ScrollToCaret();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        var error = LoadingDialog.ShowDialog(this, Text,
            progress => _plan = FolderRemoval.Review(_target, progress.CancellationToken));
        if (error != null || _plan == null)
        {
            Finish(error);
            return;
        }
        _items.Populate(_plan.Root);
        UpdateSummary();
        _cancel.Select();
    }

    private void RemoveSelection(object? sender, EventArgs e)
    {
        var plan = _plan;
        if (plan == null || !plan.HasSelection) return;
        _remove.Enabled = false;
        var attempt = new RemovalAttempt(plan);
        var error = LoadingDialog.ShowDialog(this, Localisation.UninstallSelection_DeleteProgress_Title,
            progress => attempt.Run((done, total) => progress.Report(done, total), progress.CancellationToken));
        var result = attempt.Result;
        if (result == FolderRemoval.PartialExitCode && plan.RemovedCount < plan.Root.SelectedCount && !IsDisposed)
            MessageBox.Show(this, string.Format(CultureInfo.CurrentCulture,
                CompositeFormat.Parse(Localisation.UninstallSelection_DeleteProgress_Partial), plan.RemovedCount,
                plan.Root.SelectedCount - plan.RemovedCount), Localisation.UninstallSelection_DeleteProgress_Title,
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        Finish(error, result);
    }

    // An owner/system close can return before the worker. Publish the uncertain
    // state before DeleteSelected checks cancellation and starts the first write.
    internal sealed class RemovalAttempt(RemovalPlan plan)
    {
        private const int InProgress = -1;
        private volatile int _result = 1;

        internal int? Result => _result switch { InProgress => null, var result => result };

        internal void Run(Action<int, int> report, CancellationToken token)
        {
            try
            {
                _result = plan.DeleteSelected((done, total) =>
                {
                    report(done, total);
                    if (done == 0) _result = InProgress;
                }, token);
            }
            catch (OperationCanceledException) when (plan.RemovedCount == 0)
            {
                _result = 1;
                throw;
            }
        }
    }

    internal static int RemovalExitCode(int? result, Exception? error) =>
        // A late cancellation from the progress dialog must not hide a completed worker result.
        error is null or OperationCanceledException ? result ?? FolderRemoval.PartialExitCode : 161;

    private void Finish(Exception? error, int? result = 1)
    {
        ExitCode = RemovalExitCode(result, error);
        if (IsDisposed || Disposing) return;
        if (error != null && error is not OperationCanceledException)
        {
            LogWriter.WriteExceptionToLog(error);
            MessageBox.Show(this, error.Message, Localisation.UninstallSelection_DeleteProgress_FailedTitle,
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        Close();
    }
}
