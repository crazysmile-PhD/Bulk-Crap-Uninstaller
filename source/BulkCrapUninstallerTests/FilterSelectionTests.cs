using System.Linq;
using System.Windows.Forms;
using BulkCrapUninstaller.Controls;
using BulkCrapUninstaller.Controls.Filtering;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Lists;

namespace BulkCrapUninstallerTests;

[STATestClass]
[TestCategory("BCU-109")]
public sealed class FilterSelectionTests
{
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void RemovingOrSwitchingListsDetachesThePreviousCondition(bool remove)
    {
        using var host = new Form { Opacity = 0, ShowInTaskbar = false };
        using var filters = new AdvancedFilters();
        host.Controls.Add(filters);
        host.Show();
        var previous = new FilterCondition("True", ComparisonMethod.Equals, nameof(ApplicationUninstallerEntry.IsProtected));
        filters.LoadUninstallList(new UninstallList([new Filter("First", false, previous)]));
        var rows = (ListView)filters.Controls.Find("listView1", true).Single();
        var conditions = (ListBox)filters.Controls.Find("listBoxConditions", true).Single();
        var editor = (FilterEditor)filters.Controls.Find("filterEditor", true).Single();
        var input = (TextBox)editor.Controls.Find("textBoxFilterText", true).Single();
        rows.Items[0].Selected = true;
        Assert.AreSame(previous, editor.TargetFilterCondition);

        var edits = 0;
        filters.FiltersChanged += (_, _) => edits++;
        var next = new FilterCondition("Firefox");
        if (remove)
        {
            var toolbar = (ToolStrip)filters.Controls.Find("toolStrip1", true).Single();
            toolbar.Items["toolStripButtonRemoveFilter"]!.PerformClick();
            Assert.AreEqual(0, rows.Items.Count);
        }
        else
        {
            filters.LoadUninstallList(new UninstallList([new Filter("Second", false, next)]));
        }

        Assert.AreEqual(0, rows.SelectedItems.Count);
        Assert.IsNull(editor.TargetFilterCondition);
        Assert.IsFalse(conditions.Enabled);
        Assert.AreEqual(0, conditions.Items.Count);
        Assert.IsFalse(input.Enabled);
        Assert.AreEqual(string.Empty, input.Text);
        input.Text = bool.FalseString;
        Assert.AreEqual("True", previous.FilterText);
        Assert.AreEqual(remove, filters.UnsavedChanges);
        Assert.AreEqual(remove ? 1 : 0, edits);
        if (remove) return;

        rows.Items[0].Selected = true;
        Assert.AreSame(next, editor.TargetFilterCondition);
        Assert.IsTrue(conditions.Enabled);
        Assert.AreEqual("Firefox", input.Text);
        Assert.IsTrue(input.Enabled);
        input.Text = next.FilterText + " ESR";
        Assert.AreEqual("Firefox ESR", next.FilterText);
        Assert.AreEqual(1, edits);
    }

    [TestMethod]
    public void AddingAFilterEditsTheNewRowEvenWhenSortedBeforeTheLastRow()
    {
        using var host = new Form { Opacity = 0, ShowInTaskbar = false };
        var existing = new Filter(new Filter().Name + " Z", "Keep");
        var list = new UninstallList([existing]);
        using var view = new UninstallListEditor { CurrentList = list };
        host.Controls.Add(view);
        host.Show();
        var rows = (ListView)view.Controls.Find("listView1", true).Single();
        rows.Items[0].Selected = true;
        var toolbar = (ToolStrip)view.Controls.Find("toolStrip1", true).Single();
        toolbar.Items["toolStripButtonAddFilter"]!.PerformClick();
        Assert.HasCount(2, list.Filters);
        Assert.AreSame(list.Filters[1], rows.SelectedItems[0].Tag);
        var input = (TextBox)view.Controls.Find("textBoxFilterText", true).Single();
        input.Text = list.Filters[1].Name;
        Assert.AreEqual(list.Filters[1].Name, list.Filters[1].ComparisonEntries.Single().FilterText);
        Assert.AreEqual("Keep", existing.ComparisonEntries.Single().FilterText);
    }
}
