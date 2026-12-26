using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Win32;
using UninstallTools;
using UninstallTools.Junk;
using UninstallTools.Junk.Containers;
using UninstallTools.Junk.Finders.Registry;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class OwnedRegistryTests
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("bcu-owner-");
    private readonly ReinstalledProduct _registration = new();
    private readonly string _name = "BcuFixture" + Guid.NewGuid().ToString("N");
    private readonly ApplicationUninstallerEntry _app = new() { IsRegistered = true };
    private string Protocol => @"Software\Classes\" + _name;
    private string Product => @"Software\" + _name;
    private string AppPath => @"Software\Microsoft\Windows\CurrentVersion\App Paths\" + _name + ".exe";
    private string Executable => Path.Combine(_root.FullName, _name + ".exe");

    [TestInitialize]
    public void Initialize()
    {
        _app.RegistryPath = _registration.FullName;
        _app.DisplayName = _name;
        _app.InstallLocation = _root.FullName;
        _app.DisplayIcon = Executable;
    }

    [TestCleanup]
    public void Cleanup()
    {
        _registration.Cleanup();
        foreach (var path in new[] { Product, Protocol, AppPath })
            Registry.CurrentUser.DeleteSubKeyTree(path, false);
        _root.Delete(true);
    }

    private RegistryKeyJunk[] Scan(params ApplicationUninstallerEntry[] other)
    {
        var scan = new OwnedRegistry([_app]);
        scan.Setup(other);
        return scan.FindJunk(_app).Cast<RegistryKeyJunk>().ToArray();
    }

    private void CreateProtocol()
    {
        using var key = Registry.CurrentUser.CreateSubKey(Protocol);
        key.SetValue("", "URL:" + _name);
        key.SetValue("URL Protocol", "");
        using var command = key.CreateSubKey(@"shell\open\command");
        command.SetValue("", $"\"{Executable}\" \"%1\"");
    }

    [TestMethod]
    public void ProtocolRequiresUnambiguousTreeAndOriginalApplication()
    {
        CreateProtocol();
        var item = Scan().Single();
        Assert.IsTrue(RegistryRemoval.Allows(item));
        Assert.IsFalse(RegistryRemoval.Allows(new RegistryKeyJunk(item.FullRegKeyPath, _app, item.Source)));
        using var icon = Registry.CurrentUser.CreateSubKey(Protocol + @"\DefaultIcon");
        icon.SetValue("", $"\"{Executable}\",0");
        Assert.HasCount(1, Scan());
        icon.SetValue("", @"C:\Other\app.exe,0");
        Assert.IsEmpty(Scan());
        Assert.IsFalse(OwnedRegistry.Matches(item));
        icon.SetValue("", Executable);
        using var child = Registry.CurrentUser.CreateSubKey(Protocol + @"\shell\open\command");
        child.SetValue("DelegateExecute", "foreign");
        Assert.IsEmpty(Scan());
        child.DeleteValue("DelegateExecute");
        child.SetValue("", $"\"{Executable}\" \"C:\\notes.txt\"");
        Assert.IsEmpty(Scan());
    }

    [TestMethod]
    public void AppPathsRejectsLiveExecutableSharedFolderOrReinstall()
    {
        using var key = Registry.CurrentUser.CreateSubKey(AppPath);
        key.SetValue("", Executable);
        key.SetValue("Path", _root.FullName);
        Assert.IsTrue(OwnedRegistry.Matches(Scan().Single()));
        File.WriteAllText(Executable, "fixture");
        Assert.IsEmpty(Scan());
        File.Delete(Executable);
        Assert.IsEmpty(Scan(new ApplicationUninstallerEntry { InstallLocation = _root.FullName }));
        _app.InferInstallLocation(_root.FullName);
        Assert.IsEmpty(Scan());
        _app.CapturedRegistryRoot = _root.FullName;
        var item = Scan().Single();
        _registration.Register();
        Assert.IsFalse(OwnedRegistry.Matches(item));
        Assert.IsEmpty(Scan());
    }

    [TestMethod]
    public void InstallationMetadataMustNotContainSettingsOrPersonalData()
    {
        using var key = Registry.CurrentUser.CreateSubKey(Product);
        key.SetValue("InstallDir", _root.FullName + "-other");
        Assert.IsEmpty(Scan());
        key.SetValue("InstallDir", _root.FullName);
        var item = Scan().Single();
        Assert.IsTrue(OwnedRegistry.Matches(item));
        key.SetValue("Draft", "personal");
        Assert.IsFalse(OwnedRegistry.Matches(item));
        Assert.IsEmpty(Scan());
        key.DeleteValue("Draft");
        using var child = key.CreateSubKey("Private");
        Assert.IsEmpty(Scan());
    }
}
