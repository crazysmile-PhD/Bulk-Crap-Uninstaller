using System;
using System.Reflection;
using BCU.Wpf.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Uninstaller;

namespace BulkCrapUninstallerTests;

[TestClass]
public class WpfPostUninstallCleanupTests
{
    [TestMethod]
    public void MixedBatchOnlyOffersCompletedEntriesForCleanup()
    {
        var completed = new ApplicationUninstallerEntry { DisplayName = "Completed" };
        var failed = new ApplicationUninstallerEntry { DisplayName = "Failed" };
        var skipped = new ApplicationUninstallerEntry { DisplayName = "Stopped before starting" };
        var unconfirmed = new ApplicationUninstallerEntry { DisplayName = "Vendor handoff" };
        var results = new[]
        {
            new UninstallResult(completed, UninstallStatus.Completed, ""),
            new UninstallResult(failed, UninstallStatus.Failed, "error"),
            new UninstallResult(skipped, UninstallStatus.Skipped, ""),
            new UninstallResult(unconfirmed, UninstallStatus.Unconfirmed, "")
        };

        var targets = (ApplicationUninstallerEntry[])Method("GetCompletedCleanupTargets").Invoke(null, new object[] { results });

        CollectionAssert.AreEqual(new[] { completed }, targets);
    }

    [TestMethod]
    [DataRow(false, true, 1, 1)]
    [DataRow(true, false, 1, 1)]
    [DataRow(true, true, 0, 1)]
    [DataRow(true, true, 1, 0)]
    public void CannotOfferCleanupWithoutFreshCompleteInventoryAndCompletedTarget(
        bool refreshSucceeded, bool inventoryComplete, int inventoryCount, int targetCount)
    {
        var canOffer = (bool)Method("CanOfferPostUninstallCleanup").Invoke(null,
            new object[] { refreshSucceeded, inventoryComplete, inventoryCount, targetCount });

        Assert.IsFalse(canOffer);
    }

    [TestMethod]
    public void CanOfferCleanupWhenRefreshAndTargetsAreAvailable()
    {
        var canOffer = (bool)Method("CanOfferPostUninstallCleanup").Invoke(null, new object[] { true, true, 1, 1 });
        Assert.IsTrue(canOffer);
    }

    private static MethodInfo Method(string name) =>
        typeof(AppPreferences).Assembly.GetType("BCU.Wpf.MainWindow", throwOnError: true)
            .GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic)
        ?? throw new MissingMethodException("BCU.Wpf.MainWindow", name);
}
