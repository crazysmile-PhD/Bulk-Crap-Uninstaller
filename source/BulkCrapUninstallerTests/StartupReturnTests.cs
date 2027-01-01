using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using BulkCrapUninstaller.Forms;
using BulkCrapUninstaller.Functions;
using BulkCrapUninstaller.Functions.ApplicationList;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;

namespace BulkCrapUninstallerTests;

[STATestClass]
[TestCategory("ReauditRegression")]
[TestCategory("BCU-72")]
public sealed class StartupReturnTests
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    public void StartupReturnRefreshesOnlyAnUnknownResultAfterReleasingTheGate(bool failed, bool closing)
    {
        using var main = new MainWindow();
        var list = main.uninstallerObjectListView;
        var updater = (UninstallerListViewUpdater)typeof(MainWindow).GetField("_listView", Private)!.GetValue(main)!;
        var operations = (AppUninstaller)typeof(MainWindow).GetField("_appUninstaller", Private)!.GetValue(main)!;
        list.RowChecks = true;
        var app = new ApplicationUninstallerEntry { DisplayName = "Example", IsValid = true, UninstallString = "fixture" };
        var snapshot = typeof(UninstallerListViewUpdater).GetProperty(nameof(updater.Snapshot), Private)!;
        snapshot.SetValue(updater, new InventorySnapshot([app], true));
        list.SetObjects([app]);
        list.SetChecks([app]);
        Assert.AreEqual(1, updater.SelectedUninstallerCount);

        using var release = new ManualResetEventSlim(!closing);
        var failures = 0;
        using var manager = new StartupManagerWindow([new("fixture", report =>
        {
            if (!release.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException();
            if (failed) report(new IOException("Unavailable"));
            return [];
        })], _ => failures++);
        var load = manager.ReloadAsync();
        void FinishLoad()
        {
            Assert.IsTrue(SpinWait.SpinUntil(() => { Application.DoEvents(); return load.IsCompleted; }, 5000));
            load.GetAwaiter().GetResult();
        }

        var refreshes = 0;
        try
        {
            main.RunStartupManager(owner =>
            {
                Assert.AreSame(main, owner);
                Assert.IsTrue(Monitor.IsEntered(operations.FileAccess));
                if (!closing) FinishLoad();
                var result = manager.CurrentItems;
                if (closing) manager.Dispose();
                return result;
            }, () =>
            {
                Assert.IsFalse(Monitor.IsEntered(operations.FileAccess));
                Assert.IsTrue(updater.RefreshRequired);
                Assert.AreEqual(0, list.FilteredObjects.Count);
                refreshes++;
            });
        }
        finally
        {
            release.Set();
            if (closing) FinishLoad();
        }

        Assert.AreEqual(failed ? 1 : 0, failures);
        var valid = !failed && !closing;
        Assert.AreEqual(valid ? 0 : 1, refreshes);
        Assert.AreEqual(!valid, updater.RefreshRequired);
        Assert.AreEqual(valid ? 1 : 0, updater.SelectedUninstallerCount);
        list.SetChecks([app]);
        Assert.AreEqual(valid ? 1 : 0, list.CheckedObjects.Count);

        if (!valid)
        {
            // If discovery fails, the user can retry without selecting a stale row.
            Assert.AreSame(InventorySnapshot.Empty, updater.Snapshot);
            var replacement = new ApplicationUninstallerEntry { DisplayName = "Retry", IsValid = true, UninstallString = "fixture" };
            snapshot.SetValue(updater, new InventorySnapshot([replacement], true));
            list.SetObjects([replacement]);
            Assert.AreEqual(0, updater.SelectedUninstallerCount);
            list.SetChecks([replacement]);
            Assert.AreEqual(1, updater.SelectedUninstallerCount);
        }
    }
}
