#nullable enable
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ModelList;

namespace BulkCrapUninstallerTests;

[STATestClass]
public sealed class ModelListTests
{
    private sealed record App(string Name, int Size = 1);

    [TestMethod]
    public void ColumnMenuOpensAValueFilterAndAppliesOnlyCheckedValues()
    {
        using var form = new Form { ShowInTaskbar = false };
        using var list = new ModelListView<App> { Dock = DockStyle.Fill, ShowGroups = false };
        using var column = new ModelColumn<App>
        {
            Text = Klocman.Properties.Localisation.FileInfo_ProductName, Value = app => app.Name, CanFilter = true
        };
        list.AllColumns.Add(column);
        list.RebuildColumns();
        form.Controls.Add(list);
        form.Show();
        var keep = new App("A");
        list.SetObjects([keep, new App("B"), new App("B", 3)]);
        using var menu = list.CreateHeaderMenu(column);
        var filter = (ToolStripMenuItem)menu.Items[0];
        Assert.IsTrue(filter.HasDropDownItems);
        Assert.IsEmpty(filter.DropDownItems.OfType<ToolStripControlHost>());
        menu.Show(list, new Point(10, 10));
        filter.ShowDropDown();
        var host = filter.DropDownItems.OfType<ToolStripControlHost>().Single();
        var values = (CheckedListBox)host.Control;
        Assert.AreEqual(2, values.Items.Count);
        values.SetItemChecked(1, false);
        Assert.HasCount(3, list.Rows.Visible);
        filter.DropDownItems[2].PerformClick();
        Assert.AreSame(keep, list.Rows.Visible.Single());
        filter.DropDownItems[3].PerformClick();
        Assert.HasCount(3, list.Rows.Visible);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AStaleMenuCannotFilterAHiddenColumnOrReplacementInventory(bool replace)
    {
        using var form = new Form { ShowInTaskbar = false, Opacity = 0 };
        using var list = new ModelListView<App> { Dock = DockStyle.Fill, ShowGroups = false };
        var column = new ModelColumn<App> { Text = Klocman.Properties.Localisation.FileInfo_ProductName, Value = app => app.Name };
        list.AllColumns.Add(new ModelColumn<App> { Value = app => app.Size });
        list.AllColumns.Add(column);
        list.RebuildColumns();
        form.Controls.Add(list);
        form.Show();
        list.SetObjects([new App("A"), new App("B")]);
        using var menu = list.CreateHeaderMenu(column);
        menu.Show(list, new Point(10, 10));
        var filter = (ToolStripMenuItem)menu.Items[0];
        filter.ShowDropDown();
        var choices = (CheckedListBox)filter.DropDownItems.OfType<ToolStripControlHost>().Single().Control;
        choices.SetItemChecked(1, false);
        if (replace) list.SetObjects([new App("C"), new App("D")]);
        else list.SetColumnAvailable(column, false);
        filter.DropDownItems[2].PerformClick();
        Assert.IsNull(list.Rows.GetFilter(column));
        Assert.HasCount(2, list.Rows.Visible);
        list.Dispose();
        Assert.IsTrue(choices.IsDisposed);
    }

    [TestMethod]
    public void ClearingSearchNeverRechecksHiddenApplications()
    {
        var first = new App("Audacity");
        var second = new App("Blender");
        var rows = new RowProjection<App>();
        rows.Replace([first, second], false);
        rows.Rebuild();
        rows.SetChecks([first, second]);
        rows.Filter = app => app.Name.Contains("Blender", StringComparison.OrdinalIgnoreCase);
        rows.Rebuild();
        Assert.AreSame(second, rows.Checked.Single());
        rows.Filter = null;
        rows.Rebuild();
        Assert.HasCount(2, rows.Visible);
        Assert.AreSame(second, rows.Checked.Single());
    }

    [TestMethod]
    public void EqualInstallationsStayDistinctEvenWhenAnInventoryIsReplaced()
    {
        var first = new App("Player");
        var second = new App("Player");
        var rows = new RowProjection<App>();
        rows.Replace([first, first, second], false);
        rows.Rebuild();
        rows.SetChecks([second]);
        Assert.HasCount(2, rows.Visible);
        Assert.IsFalse(rows.IsChecked(first));
        Assert.IsTrue(rows.IsChecked(second));
        rows.Replace([first, new App("Player")], true);
        rows.Rebuild();
        Assert.IsEmpty(rows.Checked);
        Assert.IsFalse(rows.Toggle(second));
    }

    [TestMethod]
    public void SortingUsesNumericKeysOncePerVisibleRowAndPreservesChecks()
    {
        var calls = 0;
        using var column = new ModelColumn<App>
        {
            Value = app => { calls++; return app.Size; },
            Format = value => value + " MB"
        };
        var rows = new RowProjection<App> { Primary = column, Filter = app => app.Size % 2 == 0 };
        rows.Replace(Enumerable.Range(0, 10000).Reverse().Select(i => new App("Sample", i)), false);
        rows.Rebuild();
        Assert.AreEqual(5000, calls);
        Assert.AreEqual(2, rows.Visible[1].Size);
        var original = rows.Visible[3];
        rows.SetChecks([original]);
        rows.Direction = SortOrder.Descending;
        rows.Rebuild();
        Assert.AreEqual(9998, rows.Visible[0].Size);
        Assert.AreSame(original, rows.Checked.Single());
    }

    [TestMethod]
    public void ColumnFilterAndSearchAreIntersectedBeforeSelection()
    {
        using var column = new ModelColumn<App> { Value = app => app.Name };
        var rows = new RowProjection<App> { Filter = app => app.Size > 4 };
        rows.Replace([new App("B", 5), new App("A", 6), new App("A", 4)], false);
        rows.SetFilter(column, new HashSet<string>(StringComparer.Ordinal) { "A" });
        rows.Rebuild();
        rows.SetChecks(rows.Source);
        Assert.AreEqual(6, rows.Checked.Single().Size);
        rows.SetChecks(rows.Checked);
        Assert.AreEqual(6, rows.Checked.Single().Size);
    }

    [TestMethod]
    public void MultiRowMoveRetainsOrderAndNeverDropsEqualEntries()
    {
        var a = new App("A");
        var b = new App("A");
        var c = new App("C");
        var d = new App("D");
        var rows = new RowProjection<App>();
        rows.Replace([a, b, c, d], false);
        rows.Move([c, a], 4);
        Assert.HasCount(4, rows.Source);
        Assert.AreSame(b, rows.Source[0]);
        Assert.AreSame(d, rows.Source[1]);
        Assert.AreSame(a, rows.Source[2]);
        Assert.AreSame(c, rows.Source[3]);
    }

    [TestMethod]
    public void LayoutKeepsTheSortTargetAcrossHiddenColumnsAndRejectsMalformedStateAtomically()
    {
        using var list = new ModelListView<App>();
        using var first = new ModelColumn<App> { Hideable = false, Width = list.LogicalToDeviceUnits(210) };
        using var hidden = new ModelColumn<App> { IsVisible = false };
        using var last = new ModelColumn<App> { Width = list.LogicalToDeviceUnits(112) };
        list.AllColumns.AddRange([first, hidden, last]);
        list.RebuildColumns();
        last.DisplayIndex = 0;
        list.Rows.Primary = last;
        list.Rows.Direction = SortOrder.Descending;
        var saved = list.SaveState();
        first.Width = 160;
        list.Rows.Primary = first;
        list.Rows.Direction = SortOrder.Ascending;
        hidden.IsVisible = true;
        list.RebuildColumns();
        Assert.IsTrue(list.RestoreState(saved));
        Assert.AreEqual(list.LogicalToDeviceUnits(210), first.Width);
        Assert.AreEqual(0, last.DisplayIndex);
        Assert.IsFalse(hidden.IsVisible);
        Assert.AreSame(last, list.Rows.Primary);
        Assert.AreEqual(SortOrder.Descending, list.Rows.Direction);

        var malformed = saved.Replace("210", "99", StringComparison.Ordinal).Replace("112", "-9", StringComparison.Ordinal);
        Assert.IsFalse(list.RestoreState(malformed));
        Assert.IsFalse(list.RestoreState(saved.Replace("\"Position\":1", "\"Position\":0", StringComparison.Ordinal)));
        Assert.IsFalse(list.RestoreState(saved.Replace("\"Sort\":2", "\"Sort\":3", StringComparison.Ordinal)));
        Assert.IsFalse(list.RestoreState("{}"));
        Assert.IsFalse(list.RestoreState(new string('A', 65537)));
        Assert.AreEqual(list.LogicalToDeviceUnits(210), first.Width);
    }

    [TestMethod]
    public void VirtualListKeepsChecksAndSelectionThroughGroupsAndClearsStaleRows()
    {
        using var form = new Form { ShowInTaskbar = false, ClientSize = new Size(600, 360) };
        using var list = new ModelListView<App> { Dock = DockStyle.Fill, ShowGroups = false, Virtualize = true, RowChecks = true };
        using var column = new ModelColumn<App> { Text = Klocman.Properties.Localisation.FileInfo_ProductName, Value = app => app.Name, Width = 250 };
        list.AllColumns.Add(column);
        list.Columns.Add(column);
        list.Rows.Primary = column;
        form.Controls.Add(list);
        form.Show();
        var a = new App("A");
        var b = new App("B");
        list.SetObjects([b, a]);
        Assert.IsTrue(list.VirtualMode);
        Assert.AreSame(a, list.Items[0].Tag);
        Assert.IsTrue(list.GetItemRect(0).Height >= list.LogicalToDeviceUnits(40));
        list.SetChecks([b]);
        list.SelectObjects([b]);
        list.ShowGroups = true;
        list.Rebuild();
        Assert.IsFalse(list.VirtualMode);
        Assert.HasCount(2, list.Groups);
        Assert.AreSame(b, list.CheckedObjects.Single());
        Assert.AreSame(b, list.SelectedObjects.Single());
        list.ShowGroups = false;
        list.Rebuild();
        Assert.IsTrue(list.VirtualMode);
        Assert.AreSame(b, list.CheckedObjects.Single());
        Assert.AreSame(b, list.SelectedObjects.Single());
        list.SetObjects([]);
        Assert.IsEmpty(list.CheckedObjects);
        Assert.IsEmpty(list.SelectedObjects);
        Assert.AreEqual(0, list.VirtualListSize);
    }
}
