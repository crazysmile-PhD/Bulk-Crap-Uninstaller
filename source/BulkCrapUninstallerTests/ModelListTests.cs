#nullable enable
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ModelList;

namespace BulkCrapUninstallerTests;

[STATestClass]
public sealed class ModelListTests
{
    private sealed record App(string Name, int Size = 1);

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
    public void LegacyLayoutRestoresOrderAndRejectsMalformedSettingsAtomically()
    {
        using var list = new ModelListView<App>();
        using var first = new ModelColumn<App> { Text = Klocman.Properties.Localisation.FileInfo_ProductName, Hideable = false };
        using var second = new ModelColumn<App> { Text = Klocman.Properties.Localisation.FileInfo_Size };
        list.AllColumns.AddRange([first, second]);
        const string xml = """
            <ObjectListViewState xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xmlns:xsd="http://www.w3.org/2001/XMLSchema">
              <VersionNumber>1</VersionNumber><NumberOfColumns>2</NumberOfColumns><CurrentView>Details</CurrentView>
              <SortColumn>1</SortColumn><LastSortOrder>Descending</LastSortOrder><IsShowingGroups>false</IsShowingGroups>
              <ColumnIsVisible><anyType xsi:type="xsd:boolean">true</anyType><anyType xsi:type="xsd:boolean">true</anyType></ColumnIsVisible>
              <ColumnDisplayIndicies><anyType>1</anyType><anyType>0</anyType></ColumnDisplayIndicies>
              <ColumnWidths><anyType>210</anyType><anyType>112</anyType></ColumnWidths>
            </ObjectListViewState>
            """;
        Assert.IsTrue(list.RestoreState(Encoding.UTF8.GetBytes(xml)));
        Assert.AreEqual(210, first.Width);
        Assert.AreEqual(0, second.DisplayIndex);
        Assert.AreSame(second, list.Rows.Primary);
        Assert.AreEqual(SortOrder.Descending, list.Rows.Direction);
        var saved = list.SaveState();
        first.Width = 160;
        Assert.IsTrue(list.RestoreState(saved));
        Assert.AreEqual(210, first.Width);
        var malformed = xml.Replace("210", "99", StringComparison.Ordinal).Replace("112", "-9", StringComparison.Ordinal);
        Assert.IsFalse(list.RestoreState(Encoding.UTF8.GetBytes(malformed)));
        Assert.IsFalse(list.RestoreState(Encoding.UTF8.GetBytes("<!DOCTYPE x>" + xml)));
        Assert.IsFalse(list.RestoreState(new byte[65537]));
        Assert.AreEqual(210, first.Width);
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
