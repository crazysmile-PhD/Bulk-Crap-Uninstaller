#nullable enable
using System;
using System.IO;
using System.Linq;
using Klocman.Tools;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Win32;
using UninstallTools.Startup.Normal;

namespace BulkCrapUninstallerTests;

[TestClass]
[TestCategory("P2Regression")]
[TestCategory("BCU-29")]
public sealed class StartupApprovalMoveTests
{
    private readonly string _root = @"Software\BCU.MoveState." + Guid.NewGuid().ToString("N");
    private const string Name = "Fixture";
    private const string Command = @"C:\Fixture\example.exe --fixture";

    private StartupPointData Point(string label) => new(false, true, false, false, label,
        @"HKEY_CURRENT_USER\" + _root + "\\" + label, @"HKEY_CURRENT_USER\" + _root + "\\" + label + "State");

    private static StartupEntry Read(StartupPointData point) =>
        StartupEntryFactory.Read([point], ex => Assert.Fail(ex.Message)).Single();

    [TestCleanup]
    public void Cleanup() => Registry.CurrentUser.DeleteSubKeyTree(_root, false);

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void AChangedApprovalCanMoveBackAfterARescan(bool disabled, bool rescan)
    {
        var a = Point("A");
        var b = Point("B");
        using var source = RegistryTools.CreateSubKeyRecursively(a.Path);
        using var state = RegistryTools.CreateSubKeyRecursively(a.ApprovalPath);
        source.SetValue(Name, Command);
        state.SetValue(Name, new byte[] { disabled ? (byte)3 : (byte)2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 });
        var item = Read(a);
        StartupEntryManager.Move(item, b);
        Assert.IsNull(state.GetValue(Name));
        if (rescan) item = Read(b);
        item.Disabled = !disabled;
        StartupEntryManager.Move(item, a);
        Assert.AreEqual(Command, source.GetValue(Name));
        Assert.AreEqual(!disabled, Read(a).Disabled);
        using var oldState = RegistryTools.OpenRegistryKey(b.ApprovalPath);
        Assert.IsNull(oldState?.GetValue(Name));
    }

    [TestMethod]
    public void AReplacementAtTheSourceRetainsItsOwnApproval()
    {
        var a = Point("A");
        var b = Point("B");
        using var source = RegistryTools.CreateSubKeyRecursively(a.Path);
        source.SetValue(Name, Command);
        var item = Read(a);
        item.Disabled = true;
        using var state = RegistryTools.OpenRegistryKey(a.ApprovalPath, true)!;
        var before = (byte[])state.GetValue(Name)!;
        StartupEntryManager.Move(item, b, original =>
        {
            StartupEntryManager.Delete(original);
            source.SetValue(Name, "other");
        });
        CollectionAssert.AreEqual(before, (byte[])state.GetValue(Name)!);
        item.Disabled = false;
        Assert.Throws<IOException>(() => StartupEntryManager.Move(item, a));
        Assert.AreEqual("other", source.GetValue(Name));
        CollectionAssert.AreEqual(before, (byte[])state.GetValue(Name)!);
        Assert.AreEqual(Command, Read(b).RawValue);
    }

    [TestMethod]
    public void AnApprovalChangeSinceDiscoveryBlocksTheMoveEvenIfItsFlagMatches()
    {
        var a = Point("A");
        using var source = RegistryTools.CreateSubKeyRecursively(a.Path);
        source.SetValue(Name, Command);
        var item = Read(a);
        item.Disabled = true;
        using var state = RegistryTools.OpenRegistryKey(a.ApprovalPath, true)!;
        var newer = new byte[] { 3, 0, 0, 0, 7, 0, 0, 0, 0, 0, 0, 0 };
        state.SetValue(Name, newer);
        Assert.Throws<IOException>(() => StartupEntryManager.Move(item, Point("B")));
        CollectionAssert.AreEqual(newer, (byte[])state.GetValue(Name)!);
        Assert.IsTrue(item.StillExists());
    }

    [TestMethod]
    public void AConcurrentApprovalWriteAfterSourceRemovalCannotBeUndone()
    {
        var a = Point("A");
        var b = Point("B");
        using var source = RegistryTools.CreateSubKeyRecursively(a.Path);
        source.SetValue(Name, Command);
        var item = Read(a);
        item.Disabled = true;
        using var state = RegistryTools.OpenRegistryKey(a.ApprovalPath, true)!;
        var replacement = new byte[] { 2, 0, 0, 0, 7, 0, 0, 0, 0, 0, 0, 0 };
        Assert.Throws<IOException>(() => StartupEntryManager.Move(item, b, original =>
        {
            StartupEntryManager.Delete(original);
            state.SetValue(Name, replacement);
        }));
        Assert.AreSame(b, item.Point);
        Assert.IsTrue(item.StillExists());
        Assert.AreEqual(Command, Read(b).RawValue);
        CollectionAssert.AreEqual(replacement, (byte[])state.GetValue(Name)!);
    }
}
