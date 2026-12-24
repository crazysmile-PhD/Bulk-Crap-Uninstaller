using System;
using System.IO;
using System.Windows.Forms;
using Klocman;
using UniversalUninstaller.Properties;

namespace UniversalUninstaller;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var quiet = Array.Exists(args, static arg => arg.Equals("/q", StringComparison.OrdinalIgnoreCase));
        var targets = Array.FindAll(args, static arg => !arg.Equals("/q", StringComparison.OrdinalIgnoreCase));
        if (args.Length != (quiet ? 2 : 1) || targets.Length != 1 || !FolderRemoval.IsCandidate(targets[0]))
        {
            if (!quiet)
                MessageBox.Show(Localisation.Program_ShowInvalidArgsBox_Message, Localisation.Program_ShowInvalidArgsBox_Title,
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            return 11;
        }

        try
        {
            if (quiet) return FolderRemoval.Review(targets[0]).DeleteSelected();
            ApplicationConfiguration.Initialize();
            using var window = new UninstallSelection(new DirectoryInfo(targets[0]));
            Application.Run(window);
            return window.ExitCode;
        }
        catch (Exception ex) when (ExternalFailure.Windows(ex) || ex is ArgumentException or NotSupportedException or OverflowException)
        {
            LogWriter.WriteExceptionToLog(ex);
            return 161;
        }
    }
}
