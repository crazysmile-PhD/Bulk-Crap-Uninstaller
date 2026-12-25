#nullable enable
using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using BulkCrapUninstaller.Properties;
using Klocman;
using Klocman.Forms;
using Klocman.Forms.Tools;

namespace BulkCrapUninstaller.Forms;

internal static class GitHubIssue
{
    private static int _showing;

    internal static void Install()
    {
        ActivityHistory.Current.Record(ReportActivity.Launch);
        PremadeDialogs.ReportErrorAction = error => Show(error, false);
        Application.ThreadException += (_, e) => Fatal(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Fatal(e.ExceptionObject as Exception);
    }

    private static void Fatal(Exception? error)
    {
        try { Show(error, true); }
        finally { Environment.Exit(1); }
    }

    internal static void Report() => Show(null, false);

    private static void Show(Exception? error, bool fatal)
    {
        if (Interlocked.Exchange(ref _showing, 1) != 0) return;
        try
        {
            // A background failure can occur while the UI thread is blocking.
            if (fatal && Thread.CurrentThread.GetApartmentState() != ApartmentState.STA)
            {
                var thread = new Thread(() => Display(error, true));
                thread.SetApartmentState(ApartmentState.STA);
                thread.Start();
                thread.Join();
            }
            else Display(error, fatal);
        }
        finally
        {
            Volatile.Write(ref _showing, 0);
        }
    }

    private static void Display(Exception? error, bool fatal)
    {
        try
        {
            if (error != null || fatal)
            {
                var heading = fatal ? Localisable.ResourceManager.GetString("ReportCrash", CultureInfo.CurrentUICulture)
                                    : error?.GetType().Name;
                var details = error?.Message + Environment.NewLine + Environment.NewLine +
                              Localisable.ResourceManager.GetString("ReportGitHub", CultureInfo.CurrentUICulture);
                var settings = new CmbBasicSettings(Application.ProductName, heading, details,
                    SystemIcons.Error, "GitHub", Buttons.ButtonClose);
                if (CustomMessageBox.ShowDialog(fatal ? null : PremadeDialogs.DefaultOwner, settings)
                    != CustomMessageBox.PressedButton.Middle) return;
            }

            var assembly = typeof(GitHubIssue).Assembly;
            var report = new DiagnosticReport(error, assembly.GetName().Version!, AppContext.BaseDirectory, fatal,
                assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);
            var failure = report.Open(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                info => Process.Start(info)?.Dispose());
            if (failure != null)
                MessageBox.Show(failure, Application.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException and not AccessViolationException)
        {
            // This is also the last-resort crash handler. Never recurse into the regular error dialog.
            MessageBox.Show(ex.Message, Application.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
