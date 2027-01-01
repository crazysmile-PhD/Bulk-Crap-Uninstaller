#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using BulkCrapUninstaller.Functions.ApplicationList;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Properties;

namespace BulkCrapUninstallerTests;

[TestClass]
[TestCategory("P3Regression")]
[TestCategory("BCU-55")]
public sealed class DiscoveryProgressTests
{
    [TestMethod]
    [DataRow(false, false, 5)]
    [DataRow(false, true, 6)]
    [DataRow(true, false, 7)]
    [DataRow(true, true, 8)]
    public void TotalIncludesOnlyEnabledSourcesAndOneExtraDesktopStep(bool registry, bool drives, int expected)
    {
        var options = new ApplicationDiscoveryOptions
        {
            ScanRegistry = registry, ScanDrives = drives, LoadIcons = false, StartupSources = []
        };
        // Stop at the first report before any optional source is accessed.
        var first = 0;
        var total = 0;
        var desktop = 0;
        Assert.Throws<OperationCanceledException>(() => ApplicationUninstallerFactory.GetUninstallerEntries(stage =>
        {
            first = stage.CurrentCount;
            total = stage.TotalCount;
            desktop = UninstallerListViewUpdater.IncludingIconStep(stage);
            throw new OperationCanceledException();
        }, options, [], _ => Assert.Fail()));
        Assert.AreEqual(1, first);
        Assert.AreEqual(expected, total);
        Assert.AreEqual(expected + 1, desktop);
    }

    [TestMethod]
    public void DiscoveryWithoutRegistryOrDrivesReachesTheReportedTotalBeforeIcons()
    {
        var options = new ApplicationDiscoveryOptions
        {
            ScanRegistry = false, ScanDrives = false, LoadIcons = false, StartupSources = []
        };
        var updates = new List<(int Current, int Total, string Name)>();
        ApplicationUninstallerFactory.GetUninstallerEntries(
            stage => updates.Add((stage.CurrentCount, stage.TotalCount, stage.Message)), options, [], _ => { });
        Assert.IsTrue(updates.Select(p => p.Current).Distinct().SequenceEqual([1, 2, 3, 4, 5]));
        Assert.IsTrue(updates.Zip(updates.Skip(1)).All(pair => pair.First.Current <= pair.Second.Current));
        Assert.AreEqual(Localisation.Progress_Startup, updates[^1].Name);
        Assert.IsTrue(updates.All(stage => stage.Total == updates[^1].Current));
    }
}
