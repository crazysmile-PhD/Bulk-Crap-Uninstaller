#nullable enable
using System;
using System.Windows.Forms;
using BulkCrapUninstaller.Controls.Filtering;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;

namespace BulkCrapUninstallerTests;

[STATestClass]
[TestCategory("P3Regression")]
[TestCategory("BCU-42")]
public sealed class PendingIconTests
{
    [TestMethod]
    public void ReplacingUnpublishedIconsReleasesEachListExactlyOnce()
    {
        using var getter = new UninstallerIconGetter();
        getter.UpdateIconList([]);
        var first = getter.IconList!;
        var releases = 0;
        first.Disposed += (_, _) => releases++;
        getter.UpdateIconList([]);
        var next = getter.IconList!;
        next.Disposed += (_, _) => releases++;
        Assert.AreNotSame(first, next);
        Assert.AreEqual(1, releases);
        getter.Dispose();
        getter.Dispose();
        Assert.AreEqual(2, releases);
    }

    [TestMethod]
    public void AWorkerFinishingAfterTheOwnerClosedCannotReattachItsResult()
    {
        using var pending = new UninstallerIconGetter();
        pending.Dispose();
        var entry = new ApplicationUninstallerEntry();
        pending.UpdateIconList([entry]);
        Assert.IsNull(pending.IconList);
        Assert.AreEqual(-1, pending.ColumnImageGetter(entry));
    }

    [TestMethod]
    [DataRow("cancel")]
    [DataRow("invalidated")]
    [DataRow("error")]
    [DataRow("success")]
    public void ARejectedRefreshCannotReplaceOrReleaseTheDisplayedIcons(string outcome)
    {
        using var displayed = new UninstallerIconGetter();
        var first = new ApplicationUninstallerEntry();
        var next = new ApplicationUninstallerEntry { IsValid = true };
        displayed.UpdateIconList([first]);
        var original = displayed.IconList!;
        var releases = 0;
        var discarded = 0;
        original.Disposed += (_, _) => releases++;
        ImageList replacement;
        using (var pending = new UninstallerIconGetter())
        {
            pending.UpdateIconList([next]);
            replacement = pending.IconList!;
            replacement.Disposed += (_, _) => discarded++;
            Exception? error = outcome switch
            {
                "cancel" => new OperationCanceledException(),
                "error" => new InvalidOperationException(),
                _ => null
            };
            var snapshot = InventorySnapshot.ForPublication(new InventorySnapshot([next], true), error, outcome == "invalidated");
            if (snapshot != InventorySnapshot.Empty) displayed.TakeFrom(pending);
        }
        var accepted = outcome == "success";
        Assert.AreSame(accepted ? replacement : original, displayed.IconList);
        Assert.AreEqual(accepted ? 1 : 0, releases);
        Assert.AreEqual(accepted ? 0 : 1, discarded);
        Assert.AreEqual(accepted ? 0 : -1, displayed.ColumnImageGetter(next));
        Assert.AreEqual(accepted ? -1 : 1, displayed.ColumnImageGetter(first));
        Assert.IsGreaterThan(0, displayed.IconList!.Images.Count);
        displayed.Dispose();
        Assert.AreEqual(1, releases);
        Assert.AreEqual(1, discarded);
    }
}
