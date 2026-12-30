#nullable enable
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using BulkCrapUninstaller.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ModelList;
using App = UninstallTools.ApplicationUninstallerEntry;

namespace BulkCrapUninstallerTests;

[STATestClass]
[TestCategory("P2Regression")]
[TestCategory("BCU-14")]
public sealed class RowActivationTests
{
    internal static ModelListView<App> CreateList(App a, App b, bool checks = true)
    {
        var list = new ModelListView<App>
        {
            Width = 700, Height = 280, RowChecks = checks, CheckOnRowClick = true, ShowGroups = false
        };
        list.AllColumns.Add(new ModelColumn<App> { Width = 270, Value = row => row.DisplayName });
        list.AllColumns.Add(new ModelColumn<App> { Width = 220, Value = _ => "Rating" });
        list.RebuildColumns();
        _ = list.Handle;
        list.SetObjects([a, b]);
        return list;
    }

    internal static void Click(ModelListView<App> list, int column, int clicks)
    {
        var cell = list.Items[0].SubItems[column].Bounds;
        var point = new Point(cell.Left + list.LogicalToDeviceUnits(65), cell.Top + cell.Height / 2);
        Assert.AreSame(list.Items[0].SubItems[column], list.HitTest(point).SubItem);
        var args = new MouseEventArgs(MouseButtons.Left, clicks, point.X, point.Y, 0);
        void Send(string method) => typeof(Control).GetMethod(method,
            BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(list, [args]);
        Send("OnMouseDown");
        if (clicks == 2) Send("OnMouseDoubleClick");
        Send("OnMouseUp");
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public void DoubleClickActsOnlyOnTheHitRowAndRestoresTheOriginalChecks(bool checkA, bool checkB)
    {
        var a = new App { DisplayName = "A" };
        var b = new App { DisplayName = "B" };
        foreach (var action in Enum.GetValues<UninstallerListDoubleClickAction>())
        {
            using var list = CreateList(a, b);
            var initial = new List<App>();
            if (checkA) initial.Add(a);
            if (checkB) initial.Add(b);
            list.SetChecks(initial);
            var properties = new List<App>();
            var uninstall = new List<App>();
            list.CellDoubleClick += (_, cell) => MainWindow.ActivateRow(list, cell.Model, action,
                properties.AddRange, uninstall.AddRange);
            Click(list, 0, 1);
            Assert.AreEqual(!checkA, list.Rows.IsChecked(a));
            Click(list, 0, 2);
            CollectionAssert.AreEquivalent(initial.ToArray(), list.CheckedObjects.ToArray(), action.ToString());
            CollectionAssert.AreEqual(action == UninstallerListDoubleClickAction.OpenProperties ? new[] { a } : [], properties);
            CollectionAssert.AreEqual(action == UninstallerListDoubleClickAction.Uninstall ? new[] { a } : [], uninstall);
        }
    }

    [TestMethod]
    public void DoubleClickDoesNotExpandHighlightedRowsOrUseAFilteredOutRow()
    {
        var a = new App { DisplayName = "A" };
        var b = new App { DisplayName = "B" };
        using var list = CreateList(a, b, false);
        list.SelectObjects([a, b]);
        var targets = new List<App>();
        void Activate() => MainWindow.ActivateRow(list, a, UninstallerListDoubleClickAction.Uninstall,
            _ => Assert.Fail(), targets.AddRange);
        Activate();
        Assert.AreSame(a, targets.Single());
        list.Rows.Filter = row => row == b;
        list.ScheduleFilterRefresh();
        Activate();
        Assert.HasCount(1, targets);
    }

    [TestMethod]
    public void DoNothingDoesNotChangeChecksWhenInvokedDirectly()
    {
        var a = new App();
        var b = new App();
        using var list = CreateList(a, b);
        list.SetChecks([b]);
        MainWindow.ActivateRow(list, a, UninstallerListDoubleClickAction.DoNothing, _ => Assert.Fail(), _ => Assert.Fail());
        Assert.AreSame(b, list.CheckedObjects.Single());
    }

    [TestMethod]
    [DataRow(true, true)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(false, false)]
    public void ARowReplacingTheFirstClickTargetCannotReceiveTheDoubleClick(bool checks, bool replace)
    {
        var a = new App { DisplayName = "A" };
        var b = new App { DisplayName = "B" };
        using var list = CreateList(a, b, checks);
        var activated = new List<App>();
        list.CellDoubleClick += (_, cell) => activated.Add(cell.Model);
        Click(list, 0, 1);
        if (replace) list.SetObjects([b]);
        else
        {
            list.Rows.Filter = app => app == b;
            list.Rebuild();
        }
        Assert.AreSame(b, list.FilteredObjects.Single());
        Click(list, 0, 2);
        Assert.IsEmpty(activated);
        Assert.IsFalse(list.Rows.IsChecked(b));

        Click(list, 0, 1);
        Click(list, 0, 2);
        Assert.AreSame(b, activated.Single());
        Assert.IsFalse(list.Rows.IsChecked(b));
    }
}
