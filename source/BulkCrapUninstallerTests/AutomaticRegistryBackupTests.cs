using System;
using System.IO;
using System.Text;
using Klocman.Tools;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Win32;
using UninstallTools;
using UninstallTools.Junk;
using UninstallTools.Junk.Containers;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class AutomaticRegistryBackupTests
{
    private readonly RegistryBackupFixture _fixture = new();
    private readonly ApplicationUninstallerEntry _app = new() { DisplayName = @"Example\..\Editor" };

    [TestCleanup]
    public void Cleanup() => _fixture.Cleanup();

    [TestMethod]
    public void RepeatedBackupsPreserveAllTypesAndNeverOverwrite()
    {
        _fixture.Populate();
        var item = new RegistryKeyJunk(_fixture.FullName, _app, null);
        var directory = Path.Combine(_fixture.Folder.FullName, "Registry Backups");
        var original = AutomaticRegistryBackup.Save(item, directory);
        RegistryBackup.Export(_fixture.Output, [_fixture.FullName]);
        using (var key = Registry.CurrentUser.OpenSubKey(_fixture.Subkey, true))
            key!.SetValue("", "Changed");
        var next = AutomaticRegistryBackup.Save(item, directory);
        Assert.AreNotEqual(original, next);
        Assert.AreEqual(directory, Path.GetDirectoryName(original));
        Assert.AreEqual(".reg", Path.GetExtension(original));
        Assert.HasCount(2, Directory.GetFiles(directory));
        CollectionAssert.AreEqual(File.ReadAllBytes(_fixture.Output), File.ReadAllBytes(original));
        StringAssert.Contains(File.ReadAllText(next, Encoding.Unicode), "@=\"Changed\"", StringComparison.Ordinal);
        Assert.IsTrue(item.RegKeyExists());
    }

    [TestMethod]
    [DataRow("Number")]
    [DataRow("")]
    [DataRow("Quoted \"name\"")]
    public void NamedValueExcludesNeighborsAndChildren(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(name);
        _fixture.Populate();
        using (var key = Registry.CurrentUser.OpenSubKey(_fixture.Subkey, true))
            key!.SetValue("", "");
        var item = new RegistryValueJunk(_fixture.FullName, name, _app, null);
        var destination = AutomaticRegistryBackup.Save(item, _fixture.Folder.FullName);
        RegistryBackup.ExportValue(_fixture.Output, _fixture.FullName, name);
        CollectionAssert.AreEqual(File.ReadAllBytes(_fixture.Output), File.ReadAllBytes(destination));
        if (name.Length == 0)
            StringAssert.Contains(File.ReadAllText(destination, Encoding.Unicode), "@=\"\"", StringComparison.Ordinal);
        Assert.IsTrue(item.RegKeyExists());
    }

    [TestMethod]
    public void MissingKeyAndUnrepresentableNameDoNotProduceBackups()
    {
        var item = new RegistryKeyJunk(_fixture.FullName, _app, null);
        Assert.Throws<IOException>(() => AutomaticRegistryBackup.Save(item, _fixture.Folder.FullName));
        using var key = Registry.CurrentUser.CreateSubKey(_fixture.Subkey);
        key.SetValue("bad\r\nname", "keep");
        Assert.Throws<IOException>(() => AutomaticRegistryBackup.Save(item, _fixture.Folder.FullName));
        Assert.IsEmpty(_fixture.Folder.GetFiles());
        Assert.AreEqual("keep", key.GetValue("bad\r\nname"));
    }

    [TestMethod]
    public void UnusableBackupLocationFailsClosed()
    {
        _fixture.Populate();
        var item = new RegistryKeyJunk(_fixture.FullName, _app, null);
        File.WriteAllText(_fixture.Output, "prior");
        Assert.Throws<IOException>(() => AutomaticRegistryBackup.Save(item, _fixture.Output));
        Assert.Throws<IOException>(() => AutomaticRegistryBackup.Save(item, "relative"));
        Assert.IsTrue(item.RegKeyExists());
        Assert.AreEqual("prior", File.ReadAllText(_fixture.Output));
        Assert.HasCount(1, _fixture.Folder.GetFiles());
    }
}
