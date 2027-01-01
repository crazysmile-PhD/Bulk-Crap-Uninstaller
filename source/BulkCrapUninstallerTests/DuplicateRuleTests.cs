#nullable enable
using System;
using BulkCrapUninstaller.Controls;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Lists;

namespace BulkCrapUninstallerTests;

[STATestClass]
[TestCategory("P3Regression")]
[TestCategory("BCU-58")]
public sealed class DuplicateRuleTests
{
    [TestMethod]
    [DataRow("same", false)]
    [DataRow("case", false)]
    [DataRow("blank", false)]
    [DataRow("opposite", true)]
    [DataRow("another", true)]
    [DataRow("publisher", true)]
    public void OnlyChangedRulesMakeASavedListDirty(string action, bool changes)
    {
        using var editor = new AdvancedFilters();
        var first = new ApplicationUninstallerEntry { DisplayName = "Example", InstallLocation = @"C:\One" };
        var list = new UninstallList();
        list.AddApplications([first], false);
        editor.LoadUninstallList(list);
        var updates = 0;
        editor.FiltersChanged += (_, _) => updates++;
        var item = new ApplicationUninstallerEntry
        {
            DisplayName = action switch { "blank" => "  ", "case" => "EXAMPLE", _ => "Example" },
            InstallLocation = action == "another" ? @"C:\Two" : first.InstallLocation,
            Publisher = action == "publisher" ? "Vendor" : null
        };
        editor.AddSelected([item, item], action == "opposite");
        Assert.AreEqual(changes, editor.UnsavedChanges);
        Assert.AreEqual(changes ? 1 : 0, updates);
        Assert.AreEqual(action is "another" or "publisher" ? 2 : 1, list.Filters.Count);
        Assert.AreEqual(action == "opposite", list.Filters[0].Exclude);
        editor.AddSelected([item], action == "opposite");
        Assert.AreEqual(changes ? 1 : 0, updates);
    }
}
