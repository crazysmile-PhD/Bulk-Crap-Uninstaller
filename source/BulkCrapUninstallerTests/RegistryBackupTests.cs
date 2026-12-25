#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Text;
using Klocman.Tools;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Win32;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class RegistryBackupTests
{
    private readonly RegistryBackupFixture _fixture = new();

    [TestCleanup]
    public void Cleanup() => _fixture.Cleanup();

    [TestMethod]
    public void ExportPreservesTypesEscapingAndLiteralSlashesWithoutDuplicateSections()
    {
        _fixture.Populate();
        RegistryBackup.Export(_fixture.Output, [_fixture.FullName, @"HKCU\" + _fixture.Subkey + @"\child/one"]);
        var text = File.ReadAllText(_fixture.Output, Encoding.Unicode);
        StringAssert.Contains(text, "@=\"測試\"", StringComparison.Ordinal);
        StringAssert.Contains(text, "\"Quoted \\\"name\\\"\"=\"C:\\\\Program Files\\\\Example\"", StringComparison.Ordinal);
        StringAssert.Contains(text, "\"Number\"=dword:ffffffff", StringComparison.Ordinal);
        StringAssert.Contains(text, "\"Large\"=hex(b):", StringComparison.Ordinal);
        StringAssert.Contains(text, "\"Raw\"=hex(2):", StringComparison.Ordinal);
        StringAssert.Contains(text, "\"List\"=hex(7):", StringComparison.Ordinal);
        StringAssert.Contains(text, "\"Bytes\"=hex:00,01,02", StringComparison.Ordinal);
        StringAssert.Contains(text, "\"Multiline\"=hex(1):", StringComparison.Ordinal);
        Assert.AreEqual(2, File.ReadLines(_fixture.Output).Count(line => line.StartsWith('[', StringComparison.Ordinal)));
    }

    [TestMethod]
    public void FailedBackupCannotPublishPartialOutputOrOverwriteAnEarlierBackup()
    {
        _fixture.Populate();
        File.WriteAllText(_fixture.Output, "retain");
        Assert.Throws<IOException>(() => RegistryBackup.Export(_fixture.Output, [_fixture.FullName]));
        Assert.Throws<IOException>(() => RegistryBackup.Export(_fixture.Output, [_fixture.FullName, _fixture.FullName + @"\Missing"], true));
        Assert.Throws<IOException>(() => RegistryBackup.ExportValue(_fixture.Output, _fixture.FullName, "missing"));
        Assert.AreEqual("retain", File.ReadAllText(_fixture.Output));
        Assert.HasCount(1, _fixture.Folder.GetFiles());
    }

    [TestMethod]
    public void OneSelectedBinaryValueNeverExportsItsNeighbors()
    {
        _fixture.Populate();
        RegistryBackup.ExportValue(_fixture.Output, _fixture.FullName, "Bytes");
        var text = File.ReadAllText(_fixture.Output, Encoding.Unicode);
        StringAssert.Contains(text, "\"Bytes\"=hex:", StringComparison.Ordinal);
        Assert.DoesNotContain("Number", text);
        Assert.DoesNotContain("child", text);
    }

    [TestMethod]
    public void InvalidRegFileNamesCannotCreateUnexpectedSections()
    {
        using var key = Registry.CurrentUser.CreateSubKey(_fixture.Subkey);
        key.SetValue("bad\r\nname", "ignored");
        Assert.Throws<IOException>(() => RegistryBackup.Export(_fixture.Output, [_fixture.FullName]));
        Assert.IsEmpty(_fixture.Folder.GetFiles());
    }
}
