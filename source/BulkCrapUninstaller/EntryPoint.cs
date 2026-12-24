/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using BulkCrapUninstaller.Forms;
using Klocman;
using Klocman.Forms;
using Klocman.Forms.Tools;
using Klocman.Tools;

namespace BulkCrapUninstaller;

internal static class EntryPoint
{
    private const string InstanceName = @"Global\BCU-singleinstance";
    private static Mutex? _instance;

    [STAThread]
    public static void Main(string[] args)
    {
        ReportPreview.Install();
        using var log = LogWriter.StartLogging();
        try
        {
            Directory.SetCurrentDirectory(Program.AssemblyLocation.FullName);
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
        }

        Application.SetCompatibleTextRenderingDefault(false);
        Application.EnableVisualStyles();
        // Existence of the handle denotes a running instance. No thread takes
        // ownership, so a restart only needs to close it before starting the child.
        _instance = new Mutex(false, InstanceName, out var created);
        try
        {
            if (!created)
            {
                ShowFirstInstance();
                return;
            }

            Program.PrepareSettings();
            CultureConfigurator.SetupCulture();
            if (Properties.Settings.Default.WindowDpiAware)
                Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);

            var startup = args.Contains("/startupmanager", StringComparer.OrdinalIgnoreCase) ||
                          args.Contains("/sm", StringComparer.OrdinalIgnoreCase);
            using Form window = startup ? StartupManagerWindow.ShowManagerWindow() : new MainWindow();
            Application.Run(window);
        }
        finally
        {
            Interlocked.Exchange(ref _instance, null)?.Dispose();
        }
    }

    internal static void Restart()
    {
        Interlocked.Exchange(ref _instance, null)?.Dispose();
        try
        {
            Application.Restart();
        }
        catch (Exception ex)
        {
            _instance = new Mutex(false, InstanceName);
            PremadeDialogs.GenericError(ex);
        }
    }

    private static void ShowFirstInstance()
    {
        using var current = Process.GetCurrentProcess();
        var candidates = Process.GetProcessesByName(current.ProcessName);
        try
        {
            foreach (var other in candidates)
            {
                try
                {
                    if (other.Id == current.Id || other.MainWindowHandle == IntPtr.Zero ||
                        !string.Equals(other.MainModule?.FileName, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (SetForegroundWindow(other.MainWindowHandle)) return;
                }
                catch (Exception ex)
                {
                    Trace.WriteLine(ex);
                }
            }
        }
        finally
        {
            foreach (var candidate in candidates) candidate.Dispose();
        }

        const string title = "BCUninstaller is already running";
        using var icon = DrawingTools.ExtractAssociatedIcon(Application.ExecutablePath);
        CustomMessageBox.ShowDialog(null, new CmbBasicSettings(title, title,
            "Close the previous instance before starting BCUninstaller again.", icon, Buttons.ButtonOk));
    }

    [DllImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr window);
}
