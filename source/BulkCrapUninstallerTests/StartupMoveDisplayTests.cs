#nullable enable
using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Win32;
using UninstallTools.Startup.Normal;

namespace BulkCrapUninstallerTests;

[TestClass]
[TestCategory("P3Regression")]
[TestCategory("BCU-59")]
public sealed class StartupMoveDisplayTests
{
    [TestMethod]
    [DataRow("App.lnk", true)]
    [DataRow("Name.with.dots.LNK", true)]
    [DataRow(".lnk", true)]
    [DataRow("App.lnk", false)]
    public void MovingAndReloadingAgreeOnNameAndCommand(string name, bool registry)
    {
        var source = StartupPointData.Folder(false, @"C:\Fixture\Startup");
        var destination = registry ? StartupPointData.Registry(false) : StartupPointData.Folder(true, @"C:\Fixture\Shared");
        const string command = @"C:\Fixture\bin\app.exe --startup";
        var item = new StartupEntry(source, name, command, RegistryValueKind.String, false);
        item.Moved(destination, null, null);
        var reloaded = new StartupEntry(destination, name, command, RegistryValueKind.String, false);
        Assert.AreEqual(reloaded.ProgramName, item.ProgramName);
        Assert.AreEqual(reloaded.EntryLongName, item.EntryLongName);
        Assert.AreEqual(reloaded.FullLongName, item.FullLongName);
        Assert.AreEqual(reloaded.CommandFilePath, item.CommandFilePath);
        Assert.AreEqual(reloaded.ParentShortName, item.ParentShortName);
    }
}
