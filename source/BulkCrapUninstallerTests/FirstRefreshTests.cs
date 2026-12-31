#nullable enable
using System;
using System.IO;
using BulkCrapUninstaller.Functions.ApplicationList;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;

namespace BulkCrapUninstallerTests;

[TestClass]
[TestCategory("P3Regression")]
[TestCategory("BCU-63")]
public sealed class FirstRefreshTests
{
    [TestMethod]
    [DataRow("cancel")]
    [DataRow("error")]
    [DataRow("invalidated")]
    [DataRow("empty-incomplete")]
    public void OnlyTheWindowIsInitializedAfterAnUnusableAttempt(string failure)
    {
        var state = new UninstallerListViewUpdater.RefreshState();
        var valid = new InventorySnapshot([new ApplicationUninstallerEntry()], true);
        var rejected = failure switch
        {
            "cancel" => InventorySnapshot.ForPublication(valid, new OperationCanceledException(), false),
            "error" => InventorySnapshot.ForPublication(valid, new IOException(), false),
            "invalidated" => InventorySnapshot.ForPublication(valid, null, true),
            _ => new InventorySnapshot([], false)
        };
        var initial = state.Finish(rejected);
        Assert.IsTrue(initial.FirstAttempt);
        Assert.IsFalse(initial.FirstRefresh);
        Assert.IsFalse(state.HasInventory);
        var retry = state.Finish(valid);
        Assert.IsFalse(retry.FirstAttempt);
        Assert.IsTrue(retry.FirstRefresh);
        Assert.IsTrue(state.HasInventory);
        Assert.IsFalse(state.Finish(rejected).FirstRefresh);
        Assert.IsFalse(state.Finish(valid).FirstRefresh);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ACompleteEmptyResultOrAPartialListWithEntriesCanInitializeTheView(bool complete)
    {
        var state = new UninstallerListViewUpdater.RefreshState();
        var first = state.Finish(new InventorySnapshot(complete ? [] : [new ApplicationUninstallerEntry()], complete));
        Assert.IsTrue(first.FirstAttempt);
        Assert.IsTrue(first.FirstRefresh);
        Assert.IsTrue(state.HasInventory);
    }
}
