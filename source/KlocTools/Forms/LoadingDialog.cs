/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Klocman.Forms.Tools;
using Timer = System.Windows.Forms.Timer;

namespace Klocman.Forms;

internal sealed class LoadingDialog : Form
{
    private readonly Action<LoadingProgress> _work;
    private readonly CancellationTokenSource _stop = new();
    private readonly LoadingProgress _progress;
    private readonly Timer _timer = new() { Interval = 50 };
    private readonly Label _status = StatusLabel();
    private readonly Label _detail = StatusLabel();
    private readonly Label _count = StatusLabel();
    private readonly ProgressBar _main = Bar();
    private readonly ProgressBar _sub = Bar();
    private readonly Button _cancel = new()
    {
        Name = "cancel", Text = Buttons.ButtonCancel, AutoSize = true, MinimumSize = new Size(112, 42),
        Anchor = AnchorStyles.Right, Margin = new Padding(8, 0, 0, 0)
    };
    private Task _cancellation = Task.CompletedTask;
    private bool _started;
    private bool _finished;
    private bool _released;

    internal static Form? DefaultOwner { get; set; }
    internal Exception? Error { get; private set; }

    private LoadingDialog(string title, Action<LoadingProgress> work)
    {
        _work = work;
        _progress = new LoadingProgress(_stop.Token);
        Text = title;
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = MaximizeBox = ShowIcon = ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(480, 202);

        _status.Text = title;
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 5, Padding = new Padding(18, 10, 18, 14)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        AddRow(_status, 34);
        AddRow(_main, 24);
        AddRow(_detail, 34);
        AddRow(_sub, 24);
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(_count, 0, 4);
        layout.Controls.Add(_cancel, 1, 4);
        Controls.Add(layout);
        _cancel.Click += (_, _) => Close();
        CancelButton = _cancel;
        _cancel.DialogResult = DialogResult.None;
        _timer.Tick += (_, _) => RefreshProgress();

        void AddRow(Control control, int height)
        {
            var row = layout.RowStyles.Count;
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
            layout.Controls.Add(control, 0, row);
            layout.SetColumnSpan(control, 2);
        }
    }

    private static Label StatusLabel() => new()
    {
        Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true,
        UseMnemonic = false, Margin = Padding.Empty
    };

    private static ProgressBar Bar() => new()
    {
        Dock = DockStyle.Fill, Style = ProgressBarStyle.Marquee, Margin = new Padding(0, 2, 0, 5)
    };

    private void RefreshProgress()
    {
        if (_progress.TakeLatest() is not { } update) return;
        _status.Text = string.IsNullOrWhiteSpace(update.Message) ? Text : update.Message;
        _detail.Text = update.Detail ?? string.Empty;
        _sub.Visible = update.DetailMaximum > 0;
        SetBar(_main, update.Value, update.Maximum);
        if (_sub.Visible) SetBar(_sub, update.DetailValue, update.DetailMaximum);
        _count.Text = update.Maximum > 0 && update.Value >= 0
            ? string.Create(CultureInfo.CurrentCulture, $"{Math.Min(update.Value, update.Maximum):N0} / {update.Maximum:N0}")
            : string.Empty;

        static void SetBar(ProgressBar bar, int value, int maximum)
        {
            if (maximum <= 0 || value < 0) { bar.Style = ProgressBarStyle.Marquee; return; }
            bar.Style = ProgressBarStyle.Blocks;
            bar.Maximum = maximum;
            bar.Value = Math.Min(value, maximum);
        }
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (IsDisposed) return;
        if (!Modal && Owner != null)
        {
            Owner.Move += PositionNearOwner;
            Owner.Resize += PositionNearOwner;
            PositionNearOwner(this, e);
        }
        _sub.Visible = false;
        _timer.Start();
        // Return to the UI loop first. Closing before this callback must never start the action.
        BeginInvoke(() => { if (!_released && !_finished) _ = RunAsync(); });
    }

    private void PositionNearOwner(object? sender, EventArgs e)
    {
        if (Owner == null || Owner.WindowState == FormWindowState.Minimized) return;
        var screen = Screen.FromControl(Owner).WorkingArea;
        var margin = LogicalToDeviceUnits(24);
        Location = new Point(
            Math.Clamp(Owner.Right - Width - margin, screen.Left, Math.Max(screen.Left, screen.Right - Width)),
            Math.Clamp(Owner.Bottom - Height - margin, screen.Top, Math.Max(screen.Top, screen.Bottom - Height)));
    }

    private async Task RunAsync()
    {
        _started = true;
        var worker = Task.Run(() => _work(_progress), _progress.CancellationToken);
        // Observe and publish the original exception to the caller, including failures
        // that race with a close request. The UI owns state and FormClosed sees the result.
        await worker.ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
        if (_released) return;
        // Even a synchronously completed task must finish behind any close request the
        // worker already posted to this same control. An await alone can run inline.
        BeginInvoke(() => CompleteWorker(worker));
    }

    private void CompleteWorker(Task worker)
    {
        if (_released) return;
        Error = worker.Exception?.InnerException;
        if (worker.IsCanceled || _progress.CancellationToken.IsCancellationRequested)
            Error ??= new OperationCanceledException(_progress.CancellationToken);
        _finished = true;
        if (!_released) Close();
    }

    private void RequestCancellation()
    {
        if (_finished || _stop.IsCancellationRequested) return;
        _cancel.Enabled = false;
        _cancellation = _stop.CancelAsync();
        if (!_started)
        {
            _finished = true;
            Error = new OperationCanceledException(_progress.CancellationToken);
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (!_finished)
        {
            RequestCancellation();
            if (!_finished && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;
        }
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_released)
        {
            _released = true;
            if (Owner != null)
            {
                Owner.Move -= PositionNearOwner;
                Owner.Resize -= PositionNearOwner;
            }
            _timer.Dispose();
            RequestCancellation();
            _status.Dispose();
            _detail.Dispose();
            _count.Dispose();
            _main.Dispose();
            _sub.Dispose();
            _cancel.Dispose();
            if (_cancellation.IsCompletedSuccessfully) _stop.Dispose();
            else _ = ReleaseAfterCancellationAsync();
        }
        base.Dispose(disposing);
    }

    private async Task ReleaseAfterCancellationAsync()
    {
        await _cancellation.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        if (_cancellation.Exception != null) Trace.WriteLine(_cancellation.Exception);
        _stop.Dispose();
    }

    private static Form? GetOwner(Form? owner) =>
        (owner ?? DefaultOwner) is { IsHandleCreated: true, IsDisposed: false } valid ? valid : null;

    internal static LoadingDialog Show(Form? owner, string title, Action<LoadingProgress> work)
    {
        var dialog = new LoadingDialog(title, work);
        dialog.Show(GetOwner(owner));
        return dialog;
    }

    internal static Exception? ShowDialog(Form? owner, string title, Action<LoadingProgress> work)
    {
        using var dialog = new LoadingDialog(title, work);
        dialog.ShowDialog(GetOwner(owner));
        return dialog.Error;
    }
}
