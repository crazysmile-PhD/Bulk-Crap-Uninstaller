#nullable enable
using System.Linq;
using BulkCrapUninstaller.Functions.ApplicationList;
using BulkCrapUninstaller.Properties;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ModelList;
using UninstallTools;
using UninstallTools.Lists;
using App = UninstallTools.ApplicationUninstallerEntry;

namespace BulkCrapUninstallerTests;

[TestClass]
[TestCategory("P2Regression")]
[TestCategory("BCU-27")]
public sealed class DesktopFilterTests
{
    [TestMethod]
    [DataRow(0, "")]
    [DataRow(0, "sample")]
    [DataRow(1, "")]
    [DataRow(1, "sample")]
    [DataRow(2, "")]
    [DataRow(2, "sample")]
    [DataRow(3, "")]
    [DataRow(3, "sample")]
    [DataRow(3, "  ")]
    public void SwitchingEditorsKeepsExactlyTheSameRowsAndChecks(int preset, string text)
    {
        ListFilterPreset[] presets = [ListFilterPreset.Basic, ListFilterPreset.Advanced,
            ListFilterPreset.SystemComponents, ListFilterPreset.Everything];
        var settings = new Settings();
        presets[preset].ApplyTo(settings);
        var filter = new DesktopFilter(settings);
        filter.Search.FilterText = text;
        var rows = new RowProjection<App>();
        filter.Attach(rows);
        rows.Replace([
            new() { DisplayName = "sample" }, new() { DisplayName = "other" },
            new() { DisplayName = "sample MS", Publisher = "Microsoft" },
            new() { DisplayName = "sample app", UninstallerKind = UninstallerType.StoreApp },
            new() { DisplayName = "sample feature", UninstallerKind = UninstallerType.WindowsFeature },
            new() { DisplayName = "sample system", SystemComponent = true },
            new() { DisplayName = "sample protected", IsProtected = true },
            new() { DisplayName = "sample orphan", IsOrphaned = true },
            new() { DisplayName = "sample patch", IsUpdate = true }
        ], false);
        rows.Rebuild();
        var before = rows.Visible.ToArray();
        if (!string.IsNullOrEmpty(text) && string.IsNullOrWhiteSpace(text))
        {
            Assert.IsEmpty(before);
            filter.Advanced = new UninstallList(filter.GenerateEquivalentFilter());
            filter.Search.FilterText = string.Empty;
            rows.Rebuild();
            Assert.IsEmpty(rows.Visible);
            return;
        }
        Assert.IsNotEmpty(before);
        rows.SetChecks([before[0], before[^1]]);
        var checks = rows.Checked.ToArray();

        filter.Advanced = new UninstallList(filter.GenerateEquivalentFilter());
        filter.Search.FilterText = string.Empty;
        rows.Rebuild();
        CollectionAssert.AreEqual(before, rows.Visible.ToArray());
        CollectionAssert.AreEquivalent(checks, rows.Checked.ToArray());
    }

    [TestMethod]
    public void OnlyAnEnabledEmptyEditorIsUnrestrictedAndItNeverAuthorizesAnUninstallList()
    {
        var app = new App { DisplayName = "visible" };
        var list = new UninstallList();
        var filter = new DesktopFilter(new Settings()) { Advanced = list };
        Assert.IsTrue(filter.Matches(app));
        Assert.IsNull(list.TestEntry(app));
        Assert.IsFalse(list.CanUninstall);
        filter.Search.FilterText = "absent";
        Assert.IsFalse(filter.Matches(app));
        filter.Search.FilterText = string.Empty;
        list.Enabled = false;
        Assert.IsFalse(filter.Matches(app));
        list.Enabled = true;
        list.Filters.Add(new Filter("disabled", "visible") { Enabled = false });
        Assert.IsFalse(filter.Matches(app));
        Assert.IsFalse(list.CanUninstall);
    }
}
