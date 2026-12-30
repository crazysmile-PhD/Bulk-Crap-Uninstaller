#nullable enable
using System;
using System.IO;
using System.Threading;
using BulkCrapUninstaller.Functions;
using Klocman.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Junk;
using UninstallTools.Junk.Containers;

namespace BulkCrapUninstallerTests;

[TestClass]
[TestCategory("P2Regression")]
[TestCategory("BCU-20")]
public sealed class CleanupOutcomeTests
{
    private sealed class Candidate(FileInfo file, ApplicationUninstallerEntry app, Action action)
        : FileSystemJunk(file, app, null)
    {
        internal override void Delete() => action();
    }

    [TestMethod]
    [DataRow("between")]
    [DataRow("during")]
    [DataRow("never")]
    public void PartialFailuresSurviveCancellationIncludingAtTheNextProgressReport(string cancel)
    {
        using var stop = new CancellationTokenSource();
        var root = Directory.CreateTempSubdirectory("bcu-outcome-");
        try
        {
            var app = new ApplicationUninstallerEntry { DisplayName = "Fixture" };
            Candidate Item(string name, Action action)
            {
                var file = Path.Combine(root.FullName, name);
                File.WriteAllText(file, name);
                return new Candidate(new FileInfo(file), app, action);
            }
            var ok = Item("done", () => { });
            var error = new IOException("previous failure");
            var failed = Item("failed", () =>
            {
                if (cancel == "between") stop.Cancel();
                throw error;
            });
            var interrupted = Item("interrupted", () =>
            {
                if (cancel == "during") throw new OperationCanceledException();
                throw new IOException("second failure");
            });
            var last = Item("remaining", () => { });
            var source = new InventorySnapshot([app], true);
            var history = new BatchCleanupHistory();
            var review = new CleanupReview(source, _ => [ok, failed, interrupted, last], history);
            Assert.IsTrue(review.TryBeginRemoval(source, review.Candidates, () => { }));
            var result = AppUninstaller.RemoveSelected(review, new LoadingProgress(stop.Token));
            Assert.IsNotEmpty(result.Summary);
            Assert.AreEqual(cancel != "never", result.Cancelled);
            Assert.AreEqual(cancel == "never" ? 2 : 1, result.Completed.Count);
            Assert.AreEqual(cancel == "never" ? 2 : 1, result.Failures.Count);
            Assert.AreSame(failed, result.Failures[0].Item);
            Assert.AreSame(error, result.Failures[0].Error);
            StringAssert.Contains(result.Details, error.Message, StringComparison.Ordinal);
            Assert.AreSame(cancel == "during" ? interrupted : null, result.Interrupted);
            Assert.AreEqual(cancel switch { "during" => 1, "between" => 2, _ => 0 }, result.NotStarted.Count);
            if (cancel != "never")
            {
                Assert.AreSame(last, result.NotStarted[^1]);
                StringAssert.Contains(result.Details, last.GetDisplayName(), StringComparison.Ordinal);
            }
            Assert.AreEqual(cancel == "never" ? 2 : 1, review.RemovedCount);
            Assert.IsTrue(history.Contains(failed));
            Assert.AreEqual(cancel != "between", history.Contains(interrupted));
            Assert.AreEqual(cancel == "never", history.Contains(last));
            Assert.IsEmpty(review.CompletedApplications([app]));
        }
        finally { root.Delete(true); }
    }
}
