#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using BulkCrapUninstaller;
using BulkCrapUninstaller.Functions;
using BulkCrapUninstaller.Properties;
using Klocman.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Junk;
using UninstallTools.Junk.Containers;
using UninstallTools.Uninstaller;

namespace BulkCrapUninstallerTests;

[STATestClass]
[TestCategory("ReauditRegression")]
[TestCategory("BCU-73")]
public sealed class CleanupCancellationDetailsTests
{
    private sealed class Candidate(FileInfo file, ApplicationUninstallerEntry app, Action run)
        : FileSystemJunk(file, app, null)
    {
        internal override void Delete() => run();
    }

    [TestMethod]
    [DataRow("before", false)]
    [DataRow("between", true)]
    [DataRow("during", true)]
    [DataRow("failure", true)]
    [DataRow("success", false)]
    public void ShowEveryItemAfterAnAttemptedActionEvenWithoutFailures(string cancel, bool show)
    {
        using var stop = new CancellationTokenSource();
        var root = Directory.CreateTempSubdirectory("bcu-details-");
        try
        {
            var app = new ApplicationUninstallerEntry { DisplayName = "Fixture" };
            Candidate Item(string name, Action run)
            {
                var path = Path.Combine(root.FullName, name);
                File.WriteAllText(path, name);
                return new Candidate(new FileInfo(path), app, run);
            }
            var first = Item("first.tmp", () =>
            {
                if (cancel == "during") throw new OperationCanceledException();
                if (cancel is "between" or "failure") stop.Cancel();
                if (cancel == "failure") throw new IOException("fixture failure");
            });
            var second = Item("second.tmp", () => Assert.AreEqual("success", cancel));
            var source = new InventorySnapshot([app], true);
            var review = new CleanupReview(source, _ => [first, second]);
            Assert.IsTrue(review.TryBeginRemoval(source, review.Candidates, () => { }));

            if (cancel == "before") stop.Cancel();
            var result = AppUninstaller.RemoveSelected(review, new LoadingProgress(stop.Token));
            Assert.AreEqual(show, result.ShowDetails);
            Assert.AreEqual(cancel != "success", result.Cancelled);
            Assert.AreEqual(cancel switch { "success" => 2, "between" => 1, _ => 0 }, result.Completed.Count);
            Assert.AreEqual(cancel == "failure" ? 1 : 0, result.Failures.Count);
            Assert.AreSame(cancel == "during" ? first : null, result.Interrupted);
            Assert.AreEqual(cancel switch { "before" => 2, "success" => 0, _ => 1 }, result.NotStarted.Count);
            if (!show) return;

            var firstLine = cancel switch
            {
                "failure" => $"{UninstallStatus.Failed.GetLocalisedName()} — {first.GetDisplayName()}" +
                             Environment.NewLine + "fixture failure",
                "during" => UiText.Format(Localisable.CleanupInterrupted, first.GetDisplayName()),
                _ => $"{UninstallStatus.Completed.GetLocalisedName()} — {first.GetDisplayName()}"
            };
            Assert.AreEqual(firstLine + Environment.NewLine +
                UiText.Format(Localisable.CleanupNotStarted, second.GetDisplayName()), result.Details);
        }
        finally { root.Delete(true); }
    }

    [TestMethod]
    public void DialogPreservesTheEndOfLongReportsForReadingAndCopying()
    {
        var details = new string('a', 40_000) + Environment.NewLine + "last item";
        using var dialog = MessageBoxes.CleanupResult("Summary", details);
        var report = dialog.Controls.OfType<TextBox>().Single();
        report.CreateControl();
        Assert.IsTrue(report.ReadOnly);
        Assert.IsTrue(report.Multiline);
        Assert.AreEqual(ScrollBars.Vertical, report.ScrollBars);
        Assert.AreEqual("Summary" + Environment.NewLine + Environment.NewLine + details, report.Text);
    }
}
