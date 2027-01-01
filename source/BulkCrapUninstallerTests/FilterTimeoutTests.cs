#nullable enable
using System.Linq;
using BulkCrapUninstaller.Functions.ApplicationList;
using BulkCrapUninstaller.Properties;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ModelList;
using UninstallTools.Lists;
using App = UninstallTools.ApplicationUninstallerEntry;

namespace BulkCrapUninstallerTests;

[TestClass]
[TestCategory("P2Regression")]
[TestCategory("BCU-28")]
public sealed class FilterTimeoutTests
{
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void TimeoutDiscardsTheWholePassUntilTheConditionChanges(bool advanced, bool reverse)
    {
        var settings = new Settings();
        ListFilterPreset.Everything.ApplyTo(settings);
        var filter = new DesktopFilter(settings);
        var condition = advanced ? new FilterCondition() : filter.Search;
        if (advanced) filter.Advanced = new UninstallList([new Filter("include", false, condition)]);
        condition.TargetPropertyId = nameof(App.DisplayName);
        condition.FilterText = "a";
        var rows = new RowProjection<App>();
        filter.Attach(rows);
        var good = new App { DisplayName = "aa", Publisher = "a" };
        var slow = new App { DisplayName = new string('a', 80) + "!", Publisher = "a" };
        rows.Replace(reverse ? [slow, good] : [good, slow], false);
        rows.Rebuild();
        rows.SetChecks([good]);
        Assert.AreSame(good, rows.Checked.Single());

        condition.ComparisonMethod = ComparisonMethod.Regex;
        condition.FilterText = "^(a+)+$";
        rows.Rebuild();
        Assert.IsFalse(condition.IsValid);
        Assert.IsEmpty(rows.Visible);
        Assert.AreEqual(UninstallTools.Properties.Localisation.UninstallListEditor_InvalidFilter, filter.EmptyMessage(true));
        Assert.IsEmpty(rows.Checked);
        Assert.AreEqual(-1, rows.IndexOf(good));
        rows.Rebuild();
        Assert.IsEmpty(rows.Visible);

        condition.TargetPropertyId = nameof(App.Publisher);
        rows.Rebuild();
        Assert.IsTrue(condition.IsValid);
        Assert.AreEqual(Localisable.SearchNothingFoundMessage, filter.EmptyMessage(true));
        Assert.HasCount(2, rows.Visible);
        Assert.IsEmpty(rows.Checked);
    }

    [TestMethod]
    public void ChangingComparisonRestoresEvaluationButReassigningTheSameFieldDoesNot()
    {
        var condition = new FilterCondition("^(a+)+$", ComparisonMethod.Regex, nameof(App.DisplayName));
        Assert.IsNull(condition.TestEntry(new App { DisplayName = new string('a', 80) + "!" }));
        condition.TargetPropertyId = nameof(App.DisplayName);
        Assert.IsFalse(condition.IsValid);
        condition.ComparisonMethod = ComparisonMethod.Contains;
        condition.ComparisonMethod = ComparisonMethod.Regex;
        Assert.IsTrue(condition.TestEntry(new App { DisplayName = "aa" }));
    }
}
