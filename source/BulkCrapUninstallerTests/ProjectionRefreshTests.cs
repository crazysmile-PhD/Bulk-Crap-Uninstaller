#nullable enable
using System;
using System.Linq;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ModelList;

namespace BulkCrapUninstallerTests;

[STATestClass]
[TestCategory("P2Regression")]
[TestCategory("BCU-12")]
public sealed class ProjectionRefreshTests
{
    private sealed class App(string note, int size)
    {
        public string Note = note;
        public int Size = size;
        public bool Verified;
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public void ChangedNotesAndCertificateResultsReevaluateAllRows(bool virtualList, bool certificate)
    {
        using var list = new ModelListView<App> { ShowGroups = false, Virtualize = virtualList, RowChecks = true };
        var column = new ModelColumn<App> { Value = x => certificate ? x.Verified : x.Note };
        list.AllColumns.Add(column);
        list.Columns.Add(column);
        _ = list.Handle;
        var a = new App("A", 2) { Verified = true };
        var b = new App("B", 1);
        list.Rows.SetFilter(column, new(StringComparer.Ordinal) { column.TextFor(a) });
        list.SetObjects([a, b]);
        Assert.AreSame(a, list.FilteredObjects.Single());
        list.SetChecks([a]);
        list.SelectObjects([a]);
        a.Note = "Z";
        a.Verified = false;
        b.Note = "A";
        b.Verified = true;
        if (certificate) list.RefreshColumns([a, b], column);
        else list.RefreshObjects([a, b]);
        Assert.AreSame(b, list.FilteredObjects.Single());
        Assert.AreSame(b, list.Items[0].Tag);
        Assert.IsEmpty(list.SelectedObjects);
        Assert.IsEmpty(list.CheckedObjects);
        list.Rows.SetFilter(column, null);
        list.Rebuild();
        Assert.IsEmpty(list.CheckedObjects);
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    public void ChangingSizeResortsWithoutTransferringSelection(bool grouped, bool virtualList)
    {
        using var list = new ModelListView<App> { ShowGroups = grouped, Virtualize = virtualList, RowChecks = true };
        var size = new ModelColumn<App> { Value = x => x.Size };
        list.AllColumns.Add(size);
        list.Columns.Add(size);
        _ = list.Handle;
        list.Rows.Primary = size;
        var a = new App("A", 1);
        var b = new App("B", 2);
        list.SetObjects([a, b]);
        list.SetChecks([a]);
        list.SelectObjects([a]);
        a.Size = 3;
        list.RefreshColumns([a], size);
        Assert.AreSame(b, list.FilteredObjects[0]);
        Assert.AreSame(a, list.SelectedObjects.Single());
        Assert.AreSame(a, list.CheckedObjects.Single());
        if (grouped) Assert.AreEqual("3", list.Items[1].Group!.Header);
    }
}
