using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace BulkCrapUninstallerTests;

internal static class DiscoveryQueryProbe
{
    internal static ProcessStartInfo Start(string mode) =>
        new(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet.exe")
        {
            ArgumentList = { typeof(DiscoveryQueryProbe).Assembly.Location, mode }
        };

    private static int Main(string[] args)
    {
        switch (args)
        {
            case ["startup-read"]:
                return StartupProbe.Read();
            case ["registry-fixture"]:
                return RegistryBackupFixture.VerifyWindowsImport();
            case ["folder-fixture"]:
                return FolderProbe.VerifyLinkBoundary();
            case ["installed-copy", var directory]:
                Console.WriteLine(Klocman.WindowsInstaller.BcuInstallation.Find(directory).ToString("B"));
                return 0;
            case ["older-msi"]:
                return InstallerProbe.RelatedPackage(newer: false);
            case ["newer-msi"]:
                return InstallerProbe.RelatedPackage(newer: true);
            case ["msi-fixture"]:
                return InstallerProbe.Run();
            case ["deep-cleanup-fixture"]:
                return DeepCleanupProbe.Run();
            case ["real-app-probe", var registration, var script]:
                return RealAppProbe.Run(registration, script);
            case ["pipes"]:
                using (var error = Console.OpenStandardError()) error.Write(new byte[131072]);
                using (var output = Console.OpenStandardOutput())
                    output.Write(Encoding.Unicode.GetBytes(new string('A', 131072)));
                return 0;
            case ["fail"]:
                using (var output = Console.OpenStandardOutput()) output.Write("partial"u8);
                return 7;
            case ["hold-file"]:
                using (File.Open(Environment.GetEnvironmentVariable("BCU_QUERY_MARKER")!, FileMode.CreateNew,
                           FileAccess.Write, FileShare.None))
                    Thread.Sleep(TimeSpan.FromSeconds(30));
                return 0;
            case ["close-pipes"]:
                ClosePipe(-11);
                ClosePipe(-12);
                break;
            case ["quiet"]:
                var marker = Environment.GetEnvironmentVariable("BCU_QUERY_MARKER");
                if (string.IsNullOrWhiteSpace(marker)) return 2;
                using (var file = new StreamWriter(new FileStream(marker, FileMode.CreateNew, FileAccess.Write)))
                    file.Write(Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
                break;
            default:
                return 2;
        }

        Thread.Sleep(TimeSpan.FromSeconds(30));
        return 0;
    }

    private static void ClosePipe(int id) => new SafeFileHandle(GetStdHandle(id), ownsHandle: true).Dispose();

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("kernel32.dll")]
    private static extern IntPtr GetStdHandle(int id);
}
