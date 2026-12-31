#nullable enable
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ModelList;

namespace BulkCrapUninstallerTests;

[STATestClass]
[TestCategory("P3Regression")]
[TestCategory("BCU-50")]
public sealed class OptionalColumnTests
{
    private static ModelListView<object> List()
    {
        var list = new ModelListView<object>();
        list.AllColumns.Add(new ModelColumn<object> { Width = 100, Hideable = false });
        list.AllColumns.Add(new ModelColumn<object> { Width = 96 });
        list.AllColumns.Add(new ModelColumn<object> { Width = 102 });
        list.AllColumns.Add(new ModelColumn<object> { Width = 120 });
        list.RebuildColumns();
        return list;
    }

    [TestMethod]
    [DataRow(false, false, false)]
    [DataRow(false, true, false)]
    [DataRow(true, false, false)]
    [DataRow(true, true, false)]
    [DataRow(false, false, true)]
    [DataRow(false, true, true)]
    [DataRow(true, false, true)]
    [DataRow(true, true, true)]
    public void AvailabilityDoesNotRewriteTheSavedCertificateOrRatingPreference(
        bool certificates, bool ratings, bool enabled)
    {
        using var list = List();
        list.AllColumns[1].IsVisible = certificates;
        list.AllColumns[2].IsVisible = ratings;
        list.RebuildColumns();
        var saved = list.SaveState();
        using var next = List();
        Assert.IsTrue(next.RestoreState(saved));
        var certificate = next.AllColumns[1];
        var rating = next.AllColumns[2];
        next.SetColumnAvailable(certificate, enabled);
        next.SetColumnAvailable(rating, enabled);
        next.SetColumnAvailable(certificate, enabled);
        Assert.AreEqual(enabled && certificates, certificate.IsVisible);
        Assert.AreEqual(enabled && ratings, rating.IsVisible);

        using var restart = List();
        Assert.IsTrue(restart.RestoreState(next.SaveState()));
        Assert.AreEqual(certificates, restart.AllColumns[1].IsVisible);
        Assert.AreEqual(ratings, restart.AllColumns[2].IsVisible);
        next.SetColumnAvailable(rating, true);
        next.SetColumnAvailable(certificate, true);
        Assert.AreEqual(certificates, certificate.IsVisible);
        Assert.AreEqual(ratings, rating.IsVisible);
    }

    [TestMethod]
    public void ATemporarilyUnavailableColumnKeepsItsPlaceWhenSaving()
    {
        using var list = List();
        list.AllColumns[2].DisplayIndex = 1;
        list.SetColumnAvailable(list.AllColumns[2], false);
        list.SetColumnAvailable(list.AllColumns[1], false);
        using var restored = List();
        Assert.IsTrue(restored.RestoreState(list.SaveState()));
        var order = restored.AllColumns.OrderBy(c => c.DisplayIndex).Select(c => c.Index).ToArray();
        Assert.HasCount(4, order);
        Assert.IsTrue(order.SequenceEqual([0, 2, 1, 3]));
    }

    [TestMethod]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(false, false)]
    public void RestoringWhileFeaturesAreUnavailableKeepsTheirIndependentPositions(bool certificates, bool ratings)
    {
        using var original = List();
        original.AllColumns[2].DisplayIndex = 1;
        var state = original.SaveState();
        using var next = List();
        next.AllColumns[1].IsAvailable = certificates;
        next.AllColumns[2].IsAvailable = ratings;
        next.RebuildColumns();
        Assert.IsTrue(next.RestoreState(state));
        Assert.AreEqual(certificates, next.AllColumns[1].IsVisible);
        Assert.AreEqual(ratings, next.AllColumns[2].IsVisible);
        Assert.AreEqual(state, next.SaveState());
        next.SetColumnAvailable(next.AllColumns[2], true);
        next.SetColumnAvailable(next.AllColumns[1], true);
        Assert.AreEqual(state, next.SaveState());
        Assert.AreEqual(1, next.AllColumns[2].DisplayIndex);
        Assert.AreEqual(2, next.AllColumns[1].DisplayIndex);
    }
}
