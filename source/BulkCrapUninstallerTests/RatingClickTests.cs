#nullable enable
using System.Linq;
using BulkCrapUninstaller.Functions.Ratings;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using App = UninstallTools.ApplicationUninstallerEntry;

namespace BulkCrapUninstallerTests;

[STATestClass]
[TestCategory("P2Regression")]
[TestCategory("BCU-15")]
public sealed class RatingClickTests
{
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void RatingAndLinkCellsDoNotToggleRowsOrStartDoubleClickActions(bool checks)
    {
        var a = new App { DisplayName = "A" };
        var b = new App { DisplayName = "B" };
        using var list = RowActivationTests.CreateList(a, b, checks);
        var ratings = 0;
        var links = 0;
        var doubles = 0;
        var wrapper = new RatingManagerWrapper((rows, _) => { Assert.AreSame(a, rows.Single()); ratings++; });
        wrapper.InitializeRatingColumn(list.AllColumns[1], list);
        list.CellDoubleClick += (_, _) => doubles++;
        list.SetChecks([b]);
        RowActivationTests.Click(list, 1, 1);
        RowActivationTests.Click(list, 1, 2);
        Assert.AreEqual(1, ratings);
        Assert.AreEqual(0, doubles);
        Assert.AreSame(b, list.CheckedObjects.Single());
        list.AllColumns[0].FollowLink = _ => links++;
        RowActivationTests.Click(list, 0, 1);
        Assert.AreEqual(1, links);
        Assert.AreSame(b, list.CheckedObjects.Single());
        list.AllColumns[0].FollowLink = null;
        RowActivationTests.Click(list, 0, 1);
        Assert.AreEqual(checks, list.Rows.IsChecked(a));
    }
}
