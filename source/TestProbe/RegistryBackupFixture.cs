#nullable enable
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Klocman.Tools;
using Microsoft.Win32;

namespace BulkCrapUninstallerTests;

internal sealed class RegistryBackupFixture
{
    private static readonly string[] Values = ["one", "二"];
    internal string Subkey { get; } = @"Software\BCUFixture-" + Guid.NewGuid().ToString("N");
    internal DirectoryInfo Folder { get; } = Directory.CreateTempSubdirectory("bcu-backup-");
    internal string Output => Path.Combine(Folder.FullName, "BCU fixture.reg");
    internal string FullName => @"HKEY_CURRENT_USER\" + Subkey;

    internal void Cleanup()
    {
        Registry.CurrentUser.DeleteSubKeyTree(Subkey, false);
        Folder.Delete(true);
    }

    internal void Populate()
    {
        using var key = Registry.CurrentUser.CreateSubKey(Subkey);
        key.SetValue("", "測試", RegistryValueKind.String);
        key.SetValue("Quoted \"name\"", @"C:\Program Files\Example", RegistryValueKind.String);
        key.SetValue("Number", -1, RegistryValueKind.DWord);
        key.SetValue("Large", long.MaxValue, RegistryValueKind.QWord);
        key.SetValue("Raw", @"%TEMP%\test", RegistryValueKind.ExpandString);
        key.SetValue("List", Values, RegistryValueKind.MultiString);
        key.SetValue("Bytes", Enumerable.Range(0, 150).Select(i => (byte)i).ToArray(), RegistryValueKind.Binary);
        using var child = key.CreateSubKey("child/one");
        child.SetValue("Multiline", "a\r\nb");
    }

    // Import is restricted to this process's generated, inert, disposable HKCU key
    // on a GitHub-hosted Windows runner. Never import a user-provided .reg file.
    internal static int VerifyWindowsImport()
    {
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true" ||
            Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") != "github-hosted") return 2;
        var fixture = new RegistryBackupFixture();
        try
        {
            fixture.Populate();
            RegistryBackup.Export(fixture.Output, [fixture.FullName]);
            Registry.CurrentUser.DeleteSubKeyTree(fixture.Subkey);
            var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "reg.exe"))
                { ArgumentList = { "import", fixture.Output }, UseShellExecute = false };
            using var process = Process.Start(info) ?? throw new IOException("Unable to start reg.exe.");
            if (!process.WaitForExit(30000) || process.ExitCode != 0) return 3;
            var copy = Path.Combine(fixture.Folder.FullName, "after.reg");
            RegistryBackup.Export(copy, [fixture.FullName]);
            if (!File.ReadAllBytes(fixture.Output).AsSpan().SequenceEqual(File.ReadAllBytes(copy)))
                throw new InvalidDataException("Export after reg.exe import differs from the original.");
            return 0;
        }
        finally { fixture.Cleanup(); }
    }
}
