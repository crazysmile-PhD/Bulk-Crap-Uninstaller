#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Klocman;
using Klocman.Tools;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools.Factory;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class WindowsCommandsTests
{
    [TestMethod]
    public void StartupManagementUsesTheSystemConsoleWithOneFixedSnapIn()
    {
        var scheduler = WindowsCommands.ScheduledTasks();
        var services = WindowsCommands.Services();
        foreach (var start in new[] { scheduler, services })
        {
            Assert.AreEqual(Path.Combine(Environment.SystemDirectory, "mmc.exe"), start.FileName);
            Assert.IsFalse(start.UseShellExecute);
            Assert.AreEqual(1, start.ArgumentList.Count);
        }
        Assert.AreEqual(Path.Combine(Environment.SystemDirectory, "taskschd.msc"), scheduler.ArgumentList[0]);
        Assert.AreEqual(Path.Combine(Environment.SystemDirectory, "services.msc"), services.ArgumentList[0]);
    }

    [TestMethod]
    public void SettingsAndSystemProtectionOpenWindowsToolsOutsideTheInventory()
    {
        var apps = WindowsCommands.InstalledApps();
        Assert.AreEqual("ms-settings:appsfeatures", apps.FileName);
        Assert.AreEqual(string.Empty, apps.Arguments);
        Assert.IsTrue(apps.UseShellExecute);
        var protection = WindowsCommands.SystemProtection();
        Assert.AreEqual(Path.Combine(Environment.SystemDirectory, "SystemPropertiesProtection.exe"), protection.FileName);
        Assert.IsFalse(protection.UseShellExecute);
        Assert.AreEqual(string.Empty, protection.Arguments);
        var helpers = ApplicationUninstallerFactory.GetRequiredHelperFileNames(new ApplicationDiscoveryOptions());
        CollectionAssert.AreEquivalent((string[])["OculusHelper.exe", "SteamHelper.exe", "StoreAppHelper.exe"], helpers.ToArray());
    }

    [TestMethod]
    public void ExplorerCannotBeRedirectedByTheWorkingDirectoryOrAnEmbeddedQuote()
    {
        const string file = @"C:\Demo\Parts, Inc\比較.zip";
        var start = WindowsCommands.ShowInExplorer(file);
        Assert.AreEqual(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), start.FileName);
        Assert.AreEqual($"/select,\"{file}\"", start.Arguments);
        Assert.IsFalse(start.UseShellExecute);
        Assert.ThrowsExactly<ArgumentException>(() => WindowsCommands.ShowInExplorer(file + "\" /another"));
    }

    [TestMethod]
    public void OpenFolderTargetsExplorerAndCannotRunAnExecutableFromTheInventory()
    {
        var start = WindowsCommands.OpenDirectory(Environment.SystemDirectory);
        Assert.AreEqual(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), start.FileName);
        Assert.IsFalse(start.UseShellExecute);
        Assert.AreEqual(1, start.ArgumentList.Count);
        Assert.AreEqual(Environment.SystemDirectory, start.ArgumentList[0]);
        var file = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        Assert.ThrowsExactly<DirectoryNotFoundException>(() => WindowsCommands.OpenDirectory(file));
    }

    [TestMethod]
    [DataRow("https://example.org")]
    [DataRow(@"\\server\share\folder")]
    [DataRow(@"\\?\C:\Windows")]
    [DataRow(@"C:relative")]
    [DataRow(@"..\Apps")]
    [DataRow("C:\\Apps\\Demo\" /another")]
    [DataRow(@"C:\Apps\Demo:stream")]
    public void ExplorerRejectsNonDrivePathsBeforeReadingThem(string path)
    {
        Assert.ThrowsExactly<ArgumentException>(() => WindowsCommands.OpenDirectory(path));
        Assert.ThrowsExactly<ArgumentException>(() => WindowsCommands.ShowInExplorer(path));
    }

    [TestMethod]
    public void TheApplicationHostAndThePEHeaderAgreeAboutArchitecture()
    {
        var arch = RuntimeInformation.ProcessArchitecture;
        Assert.IsTrue(arch is Architecture.Arm64 or Architecture.X64);
        var host = Environment.ProcessPath;
        Assert.IsNotNull(host);
        Assert.AreEqual(arch == Architecture.Arm64 ? MachineType.ARM64 : MachineType.X64,
            FilesystemTools.CheckExecutableMachineType(host));
    }

    [TestMethod]
    public void OrdinaryLibraryPathsNeedNoVolumeQueries()
    {
        const string path = @"C:\Libraries\Games";
        Assert.AreSame(path, FileSystemGuard.ResolveVolumePath(path));
    }
}
