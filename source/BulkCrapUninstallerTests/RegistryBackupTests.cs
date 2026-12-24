#nullable enable
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Klocman.Tools;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Win32;

namespace BulkCrapUninstallerTests;

[TestClass]
internal sealed class RegistryBackupTests
{
    private readonly string _subkey = @"Software\BCUFixture-" + Guid.NewGuid().ToString("N");
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("bcu-backup-");
    private string Output => Path.Combine(_directory.FullName, "BCU fixture.reg");
    private string FullName => @"HKEY_CURRENT_USER\" + _subkey;

    [TestCleanup]
    public void Cleanup()
    {
        Registry.CurrentUser.DeleteSubKeyTree(_subkey, false);
        _directory.Delete(true);
    }

    private void Populate()
    {
        using var key = Registry.CurrentUser.CreateSubKey(_subkey);
        key.SetValue("", "測試", RegistryValueKind.String);
        key.SetValue("Quoted \"name\"", @"C:\Program Files\Example", RegistryValueKind.String);
        key.SetValue("Number", -1, RegistryValueKind.DWord);
        key.SetValue("Large", long.MaxValue, RegistryValueKind.QWord);
        key.SetValue("Raw", @"%TEMP%\test", RegistryValueKind.ExpandString);
        key.SetValue("List", new[] { "one", "二" }, RegistryValueKind.MultiString);
        key.SetValue("Bytes", Enumerable.Range(0, 150).Select(i => (byte)i).ToArray(), RegistryValueKind.Binary);
        using var child = key.CreateSubKey("child/one");
        child.SetValue("Multiline", "a\r\nb");
    }

    [TestMethod]
    public void ExportPreservesTypesEscapingAndLiteralSlashesWithoutDuplicateSections()
    {
        Populate();
        RegistryBackup.Export(Output, [FullName, @"HKCU\" + _subkey + @"\child/one"]);
        var text = File.ReadAllText(Output, Encoding.Unicode);
        StringAssert.Contains(text, "@=\"測試\"", StringComparison.Ordinal);
        StringAssert.Contains(text, "\"Quoted \\\"name\\\"\"=\"C:\\\\Program Files\\\\Example\"", StringComparison.Ordinal);
        StringAssert.Contains(text, "\"Number\"=dword:ffffffff", StringComparison.Ordinal);
        StringAssert.Contains(text, "\"Large\"=hex(b):", StringComparison.Ordinal);
        StringAssert.Contains(text, "\"Raw\"=hex(2):", StringComparison.Ordinal);
        StringAssert.Contains(text, "\"List\"=hex(7):", StringComparison.Ordinal);
        StringAssert.Contains(text, "\"Bytes\"=hex:00,01,02", StringComparison.Ordinal);
        StringAssert.Contains(text, "\"Multiline\"=hex(1):", StringComparison.Ordinal);
        Assert.AreEqual(2, File.ReadLines(Output).Count(line => line.StartsWith('[')));
    }

    [TestMethod]
    public void FailedBackupCannotPublishPartialOutputOrOverwriteAnEarlierBackup()
    {
        Populate();
        File.WriteAllText(Output, "retain");
        Assert.Throws<IOException>(() => RegistryBackup.Export(Output, [FullName]));
        Assert.Throws<IOException>(() => RegistryBackup.Export(Output, [FullName, FullName + @"\Missing"], true));
        Assert.Throws<IOException>(() => RegistryBackup.ExportValue(Output, FullName, "missing"));
        Assert.AreEqual("retain", File.ReadAllText(Output));
        Assert.HasCount(1, _directory.GetFiles());
    }

    [TestMethod]
    public void OneSelectedBinaryValueNeverExportsItsNeighbors()
    {
        Populate();
        RegistryBackup.ExportValue(Output, FullName, "Bytes");
        var text = File.ReadAllText(Output, Encoding.Unicode);
        StringAssert.Contains(text, "\"Bytes\"=hex:", StringComparison.Ordinal);
        Assert.DoesNotContain("Number", text);
        Assert.DoesNotContain("child", text);
    }

    [TestMethod]
    public void InvalidRegFileNamesCannotCreateUnexpectedSections()
    {
        using var key = Registry.CurrentUser.CreateSubKey(_subkey);
        key.SetValue("bad\r\nname", "ignored");
        Assert.Throws<IOException>(() => RegistryBackup.Export(Output, [FullName]));
        Assert.IsEmpty(_directory.GetFiles());
    }

    // Import is restricted to this process's generated, inert, disposable HKCU key
    // on a GitHub-hosted Windows runner. Never import a user-provided .reg file.
    internal static int VerifyWindowsImport()
    {
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true" ||
            Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") != "github-hosted") return 2;
        var fixture = new RegistryBackupTests();
        try
        {
            fixture.Populate();
            RegistryBackup.Export(fixture.Output, [fixture.FullName]);
            Registry.CurrentUser.DeleteSubKeyTree(fixture._subkey);
            var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "reg.exe"))
                { ArgumentList = { "import", fixture.Output }, UseShellExecute = false };
            using var process = Process.Start(info) ?? throw new IOException("Unable to start reg.exe.");
            if (!process.WaitForExit(30000) || process.ExitCode != 0) return 3;
            var copy = Path.Combine(fixture._directory.FullName, "after.reg");
            RegistryBackup.Export(copy, [fixture.FullName]);
            CollectionAssert.AreEqual(File.ReadAllBytes(fixture.Output), File.ReadAllBytes(copy));
            return 0;
        }
        finally { fixture.Cleanup(); }
    }
}
