#nullable enable
using System;
using BulkCrapUninstaller.Controls.Filtering;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Lists;

namespace BulkCrapUninstallerTests;

[STATestClass]
[TestCategory("P3Regression")]
[TestCategory("BCU-43")]
public sealed class SearchRetryTests
{
    [TestMethod]
    [DataRow(nameof(ApplicationUninstallerEntry.Publisher), "aaa")]
    [DataRow(nameof(ApplicationUninstallerEntry.Publisher), "b")]
    [DataRow(nameof(ApplicationUninstallerEntry.DisplayName), "aa")]
    public void AnExplicitSearchCanRetryTheSameTextAfterTimeout(string field, string value)
    {
        var filter = new FilterCondition("^(a+)+$", ComparisonMethod.Regex, nameof(ApplicationUninstallerEntry.DisplayName));
        using var editor = new FilterEditor { TargetFilterCondition = filter };
        Assert.IsNull(filter.TestEntry(new ApplicationUninstallerEntry { DisplayName = new string('a', 80) + "!" }));
        Assert.IsFalse(filter.IsValid);
        editor.Search(filter.FilterText, ComparisonMethod.Regex, field);
        var fresh = new FilterCondition(filter.FilterText, ComparisonMethod.Regex, field);
        var app = new ApplicationUninstallerEntry { Publisher = value, DisplayName = value };
        Assert.AreEqual(fresh.TestEntry(app), filter.TestEntry(app));
        Assert.IsTrue(filter.IsValid);
    }

    [TestMethod]
    public void AFieldChangeCannotMakeMalformedSyntaxValid()
    {
        var filter = new FilterCondition("[", ComparisonMethod.Regex, nameof(ApplicationUninstallerEntry.DisplayName));
        Assert.IsFalse(filter.IsValid);
        filter.TargetPropertyId = nameof(ApplicationUninstallerEntry.Publisher);
        Assert.IsFalse(filter.IsValid);
        Assert.IsNull(filter.TestEntry(new ApplicationUninstallerEntry { Publisher = "x" }));
        filter.FilterText = "^x";
        Assert.IsTrue(filter.TestEntry(new ApplicationUninstallerEntry { Publisher = "x" }));
    }
}
