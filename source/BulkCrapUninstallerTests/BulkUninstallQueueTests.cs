using System.Linq;
using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Uninstaller;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class BulkUninstallQueueTests
{
    private static BulkUninstallEntry Entry(UninstallStatus status = UninstallStatus.Waiting) =>
        new(new ApplicationUninstallerEntry { UninstallString = "synthetic.exe" }, false, status);

    private static BulkUninstallTask Queue(params BulkUninstallEntry[] entries) =>
        UninstallManager.CreateBulkUninstallTask(entries,
            new BulkUninstallConfiguration(false, true, false));

    [TestMethod]
    public void AbortingCancelsPendingEntriesAndWaitsForTheActiveUninstaller()
    {
        var active = Entry(UninstallStatus.Uninstalling);
        var pending = Entry();
        using var task = Queue(active, pending);
        task.Aborted = true;
        Assert.IsTrue(task.AdvanceQueue());
        Assert.IsTrue(active.IsRunning);
        Assert.AreEqual(UninstallStatus.Skipped, pending.CurrentStatus);
        active.CompleteAttempt(new(false, false, false, task), 0);
        Assert.AreEqual(UninstallStatus.Completed, active.CurrentStatus);
        Assert.IsFalse(task.AdvanceQueue());
    }

    [TestMethod]
    public void ReviewKeepsIndependentPausesAndDoesNotRestartProcessedEntries()
    {
        var done = Entry();
        var waiting = Entry();
        var paused = Entry(UninstallStatus.Paused);
        var skipped = Entry();
        var manuallyPaused = Entry();
        using var task = Queue(done, waiting, paused, skipped, manuallyPaused);
        Assert.IsTrue(task.WithQueuePaused(() =>
        {
            Assert.AreEqual(UninstallStatus.Paused, done.CurrentStatus);
            Assert.AreEqual(UninstallStatus.Paused, waiting.CurrentStatus);
            Assert.IsFalse(task.WithQueuePaused(() => Assert.Fail()));
            done.ForceFinished();
            skipped.SkipWaiting();
            manuallyPaused.Pause();
            waiting.Resume();
            Assert.AreEqual(UninstallStatus.Paused, waiting.CurrentStatus);
            Assert.IsTrue(task.AdvanceQueue());
        }));
        Assert.AreEqual(UninstallStatus.Completed, done.CurrentStatus);
        Assert.AreEqual(UninstallStatus.Waiting, waiting.CurrentStatus);
        Assert.AreEqual(UninstallStatus.Paused, paused.CurrentStatus);
        Assert.AreEqual(UninstallStatus.Paused, manuallyPaused.CurrentStatus);
        Assert.AreEqual(UninstallStatus.Skipped, skipped.CurrentStatus);
    }

    [TestMethod]
    public void SchedulerCannotFinishDuringReviewOrDispatchARequeuedEntry()
    {
        var entry = Entry(UninstallStatus.Failed);
        using var task = Queue(entry);
        Assert.IsTrue(task.WithQueuePaused(() =>
        {
            var tick = Task.Run(task.AdvanceQueue);
            Assert.IsTrue(tick.Wait(TimeSpan.FromSeconds(5)), "Review held the scheduler lock");
            Assert.IsTrue(tick.Result);
            Assert.IsTrue(entry.TryQueueInteractive());
            Assert.AreEqual(UninstallStatus.Paused, entry.CurrentStatus);
            Assert.IsTrue(task.AdvanceQueue());
            Assert.IsFalse(entry.IsRunning);
            entry.ForceFinished();
            Assert.IsTrue(task.AdvanceQueue());
        }));
        Assert.IsFalse(task.AdvanceQueue());
    }

    [TestMethod]
    public void ReviewCancellationReleasesQueueEvenAfterException()
    {
        var entry = Entry();
        using var task = Queue(entry);
        Assert.Throws<OperationCanceledException>(() =>
            task.WithQueuePaused(() => throw new OperationCanceledException()));
        Assert.AreEqual(UninstallStatus.Waiting, entry.CurrentStatus);
        Assert.IsTrue(task.WithQueuePaused(entry.ForceFinished));
        Assert.IsFalse(task.AdvanceQueue());
    }

    [TestMethod]
    public void RunningOperationRefusesReviewWithoutChangingWaitingEntries()
    {
        var entry = Entry();
        using var task = Queue(entry, Entry(UninstallStatus.Uninstalling));
        Assert.IsFalse(task.WithQueuePaused(() => Assert.Fail()));
        Assert.AreEqual(UninstallStatus.Waiting, entry.CurrentStatus);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AbortOrDisposeDuringReviewSkipsPendingWorkAndAllowsWorkerToExit(bool dispose)
    {
        var pending = Entry();
        var paused = Entry(UninstallStatus.Paused);
        using var task = Queue(pending, paused);
        Assert.IsTrue(task.WithQueuePaused(() =>
        {
            if (dispose) task.Dispose();
            else task.Aborted = true;
        }));
        Assert.AreEqual(UninstallStatus.Skipped, pending.CurrentStatus);
        Assert.AreEqual(UninstallStatus.Skipped, paused.CurrentStatus);
        Assert.IsFalse(task.AdvanceQueue());
        Assert.IsFalse(task.WithQueuePaused(() => Assert.Fail()));
    }

    [TestMethod]
    public void FinishedQueueAllowsReviewUntilDisposed()
    {
        using var task = Queue(Entry(UninstallStatus.Completed));
        task.Start();
        Assert.IsTrue(SpinWait.SpinUntil(() => task.Finished, TimeSpan.FromSeconds(5)));
        Assert.IsTrue(task.WithQueuePaused(() => Assert.IsTrue(task.Finished)));
        task.Dispose();
        Assert.IsFalse(task.WithQueuePaused(() => Assert.Fail()));
    }

    [TestMethod]
    public void AbortAlsoEndsAQueueContainingOnlyPreviouslyPausedJobs()
    {
        var paused = Entry(UninstallStatus.Paused);
        using var task = Queue(paused);
        Assert.IsTrue(task.AdvanceQueue());
        task.Aborted = true;
        Assert.IsFalse(task.AdvanceQueue());
        Assert.AreEqual(UninstallStatus.Skipped, paused.CurrentStatus);
    }

    [TestMethod]
    public void SimulationDrainsABatchWithoutPerEntryDelaysOrExternalProcesses()
    {
        var items = Enumerable.Range(0, 50).Select(_ => Entry()).ToArray();
        using var task = Queue(items);
        task.Start();
        Assert.IsTrue(SpinWait.SpinUntil(() => task.Finished, TimeSpan.FromSeconds(10)));
        Assert.IsTrue(items.All(item => item.Finished && !item.IsRunning && item.CurrentStatus == UninstallStatus.Completed));
    }

    [TestMethod]
    public void ResumingOrSkippingAPausedEntryWakesTheScheduler()
    {
        foreach (var resume in new[] { false, true })
        {
            var paused = Entry(UninstallStatus.Paused);
            using var task = Queue(paused);
            task.Start();
            if (resume) paused.Resume();
            else paused.SkipWaiting();
            Assert.IsTrue(SpinWait.SpinUntil(() => task.Finished, TimeSpan.FromSeconds(5)));
            Assert.AreEqual(resume ? UninstallStatus.Completed : UninstallStatus.Skipped, paused.CurrentStatus);
        }
    }

    [TestMethod]
    public void QueueConflictsUseWholeDirectoriesAndSymmetricInstallerGroups()
    {
        var first = new ApplicationUninstallerEntry { InstallLocation = @"C:\App", UninstallerKind = UninstallerType.Msiexec };
        var other = new ApplicationUninstallerEntry { InstallLocation = @"C:\AppTwo", UninstallerKind = UninstallerType.Nsis };
        Assert.IsFalse(BulkUninstallTask.Collide(first, other));
        other.InstallLocation = @"C:\App\tools";
        Assert.IsTrue(BulkUninstallTask.Collide(first, other));
        Assert.IsTrue(BulkUninstallTask.Collide(other, first));
        other.InstallLocation = @"C:\Other";
        other.UninstallerKind = UninstallerType.PowerShell;
        Assert.IsTrue(BulkUninstallTask.Collide(first, other));
        Assert.IsTrue(BulkUninstallTask.Collide(other, first));
    }
}
