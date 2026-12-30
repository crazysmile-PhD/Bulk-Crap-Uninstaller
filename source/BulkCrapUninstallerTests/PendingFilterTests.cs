#nullable enable
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ModelList;

namespace BulkCrapUninstallerTests;

[STATestClass]
[TestCategory("P2Regression")]
[TestCategory("BCU-13")]
public sealed class PendingFilterTests
{
    private sealed record App(string Name);

    [TestMethod]
    [DataRow("checks", false)]
    [DataRow("selection", false)]
    [DataRow("filtered", false)]
    [DataRow("checks", true)]
    [DataRow("selection", true)]
    [DataRow("filtered", true)]
    public void TheFirstCommandUsesTheLatestPredicateEvenBeforeTheTick(string action, bool tickFirst)
    {
        using var list = new ModelListView<App> { ShowGroups = false, RowChecks = action == "checks", Virtualize = true };
        var column = new ModelColumn<App> { Value = row => row.Name };
        list.AllColumns.Add(column);
        list.Columns.Add(column);
        _ = list.Handle;
        var a = new App("Alpha");
        var b = new App("Beta");
        list.SetObjects([a, b]);
        list.SetChecks([a, b]);
        list.SelectObjects([a, b]);
        var renders = 0;
        list.ViewChanged += (_, _) => renders++;
        list.Rows.Filter = row => row.Name == "Beta";
        list.ScheduleFilterRefresh();
        list.Rows.Filter = row => row.Name == "Alpha";
        list.ScheduleFilterRefresh();
        Assert.AreEqual(0, renders);
        if (tickFirst) list.ApplyPendingFilter();
        var target = action switch
        {
            "checks" => list.CheckedObjects.Single(),
            "selection" => list.SelectedObjects.Single(),
            _ => list.FilteredObjects.Single()
        };
        Assert.AreSame(a, target);
        Assert.AreSame(a, list.SelectedObjects.Single());
        Assert.AreSame(a, list.CheckedObjects.Single());
        list.ApplyPendingFilter();
        Assert.AreEqual(1, renders);
        list.Rows.Filter = null;
        list.ScheduleFilterRefresh();
        Assert.HasCount(2, list.FilteredObjects);
        Assert.AreSame(a, list.CheckedObjects.Single());
    }

    [TestMethod]
    public void ARebuildSatisfiesThePendingRequestWithoutASecondNotification()
    {
        using var list = new ModelListView<App>();
        list.SetObjects([new App("hidden")]);
        var count = 0;
        list.ViewChanged += (_, _) => { count++; Assert.IsEmpty(list.FilteredObjects); };
        list.Rows.Filter = _ => false;
        list.ScheduleFilterRefresh();
        list.Rebuild();
        list.ApplyPendingFilter();
        Assert.AreEqual(1, count);
    }
}
