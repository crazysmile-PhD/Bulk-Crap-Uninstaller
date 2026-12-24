#nullable enable
using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using BulkCrapUninstaller.Properties;
using Klocman;
using Klocman.Forms.Tools;

namespace BulkCrapUninstaller.Forms;

internal sealed class ReportPreview : Form
{
    private static int _showing;
    private readonly DiagnosticReport _report;
    private string? _archive;

    internal static void Install()
    {
        PremadeDialogs.PreviewErrorAction = ShowReport;
        Application.ThreadException += (_, e) => HandleCrash(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => HandleCrash(e.ExceptionObject as Exception);
    }

    private static void HandleCrash(Exception? error)
    {
        try
        {
            ShowReport(error, fatal: true);
        }
        finally
        {
            Environment.Exit(1);
        }
    }

    internal static void ShowReport(Exception? error) => ShowReport(error, fatal: false);

    private static void ShowReport(Exception? error, bool fatal)
    {
        if (Interlocked.Exchange(ref _showing, 1) != 0) return;

        void Display()
        {
            try
            {
                var version = typeof(ReportPreview).Assembly.GetName().Version!;
                var report = new DiagnosticReport(error, version, AppContext.BaseDirectory);
                using var dialog = new ReportPreview(report, fatal);
                dialog.ShowDialog();
            }
            catch (Exception ex)
            {
                // This is also the last-resort exception handler. Never recurse into PremadeDialogs.
                Trace.WriteLine(ex.GetType().Name);
                MessageBox.Show(error?.GetType().Name ?? ex.GetType().Name, Application.ProductName,
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        try
        {
            if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA) Display();
            else
            {
                var thread = new Thread(Display);
                thread.SetApartmentState(ApartmentState.STA);
                thread.Start();
                thread.Join();
            }
        }
        finally
        {
            Volatile.Write(ref _showing, 0);
        }
    }

    private static string LabelFor(string key) => Localisable.ResourceManager.GetString(key, CultureInfo.CurrentUICulture)!;

    internal ReportPreview(DiagnosticReport report, bool fatal)
    {
        _report = report;
        Text = LabelFor("ReportTitle");
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterScreen;
        MinimizeBox = false;
        MinimumSize = new Size(550, 340);
        ClientSize = new Size(690, 460);
        Padding = new Padding(16);

        var intro = new Label
        {
            Dock = DockStyle.Fill, AutoSize = true,
            Text = (fatal ? LabelFor("ReportCrash") + Environment.NewLine : string.Empty) + LabelFor("ReportPrivacy"),
            Margin = new Padding(0, 0, 0, 12)
        };
        var content = new TextBox
        {
            Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, WordWrap = true,
            ScrollBars = ScrollBars.Vertical, BackColor = SystemColors.Window, Text = report.Preview,
            Name = "reportContent", AccessibleName = Text, Margin = Padding.Empty
        };
        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft,
            Margin = new Padding(0, 10, 0, 0)
        };
        Button Add(string label, EventHandler click)
        {
            var button = new Button { Text = label, AutoSize = true, Padding = new Padding(6, 3, 6, 3) };
            button.Click += click;
            actions.Controls.Add(button);
            return button;
        }
        CancelButton = Add(Buttons.ButtonClose, (_, _) => Close());
        Add(LabelFor("ReportSave"), (_, _) => Perform(Save));
        Add(Buttons.ButtonCopy, (_, _) => Perform(() => Clipboard.SetText(report.Preview)));
        Add(LabelFor("ReportGitHub"), (_, _) => Perform(OpenGitHub));

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(intro, 0, 0);
        layout.Controls.Add(content, 0, 1);
        layout.Controls.Add(actions, 0, 2);
        Controls.Add(layout);
        content.Select(0, 0);
    }

    private void Perform(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ExternalException or InvalidOperationException)
        {
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void Save()
    {
        using var save = new SaveFileDialog
        {
            FileName = "BCU-report", Filter = LabelFor("ReportFormats"),
            AddExtension = true, RestoreDirectory = true, OverwritePrompt = true
        };
        if (save.ShowDialog(this) != DialogResult.OK) return;
        using var file = save.OpenFile();
        if (save.FilterIndex == 1) _report.WriteZip(file);
        else
        {
            using var writer = new StreamWriter(file);
            writer.Write(_report.Preview);
        }
    }

    private void OpenGitHub()
    {
        if (!File.Exists(_archive)) _archive = _report.Save(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        OpenIssue(_archive, info => Process.Start(info)?.Dispose());
    }

    // No report contents, local paths or IDs in the browser URL or command line.
    internal static void OpenIssue(string archive, Action<ProcessStartInfo> start)
    {
        try
        {
            start(new ProcessStartInfo(DiagnosticReport.Issues + "/new") { UseShellExecute = true });
        }
        finally
        {
            var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if (!Path.IsPathFullyQualified(windows)) throw new DirectoryNotFoundException();
            start(new ProcessStartInfo(Path.Combine(windows, "explorer.exe"), $"/select,\"{archive}\"")
                { UseShellExecute = false });
        }
    }
}
