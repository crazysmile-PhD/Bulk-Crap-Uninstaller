#nullable enable
using System;
using BulkCrapUninstaller.Forms;
using BulkCrapUninstaller.Properties;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Uninstaller;

namespace BulkCrapUninstallerTests;

[TestClass]
[TestCategory("P2Regression")]
[TestCategory("BCU-34")]
public sealed class ProcessWaitTests
{
    private sealed class Clock : TimeProvider
    {
        internal long Minutes { get; set; }
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => TimeSpan.FromMinutes(Minutes).Ticks;
    }

    [TestMethod]
    [DataRow("abort")]
    [DataRow("skip")]
    [DataRow("timeout")]
    public void AResidentMatchedOnlyByPathCanBeLeftRunningWithoutClaimingSuccess(string stop)
    {
        var entry = new BulkUninstallEntry(new ApplicationUninstallerEntry { UninstallerKind = UninstallerType.Msiexec },
            false, UninstallStatus.Uninstalling);
        entry.UninstallerEntry.DisplayName = "Fixture";
        using var queue = UninstallManager.CreateBulkUninstallTask([entry], new(false, false, false));
        var options = new BulkUninstallEntry.RunUninstallerOptions(false, false, false, queue);
        var clock = new Clock();
        var snapshots = 0;
        ProcessWait Snapshot()
        {
            if (++snapshots == 1) return ProcessWait.Related;
            if (snapshots > 4) Assert.Fail("Unrelated resident kept the queue blocked.");
            return ProcessWait.SameDirectory;
        }

        entry.WaitForProcesses(options, Snapshot, _ =>
        {
            if (snapshots == 1)
            {
                Assert.IsFalse(entry.CanSkip);
                clock.Minutes = 120;
                Assert.AreEqual("Fixture", UninstallProgressWindow.ActiveProcessSummary([entry]));
                return true;
            }
            Assert.IsTrue(entry.WaitingOnLocation);
            StringAssert.Contains(UninstallProgressWindow.ActiveProcessSummary([entry]),
                Localisable.UninstallWaitingOnLocation, StringComparison.Ordinal);
            Assert.IsTrue(entry.CanSkip);
            if (stop == "abort") queue.Aborted = true;
            if (stop == "skip") entry.SkipWaiting();
            if (stop == "timeout") clock.Minutes += 10;
            return true;
        }, clock);
        Assert.IsTrue(snapshots >= 2);
        Assert.AreEqual("Fixture", UninstallProgressWindow.ActiveProcessSummary([entry]));
        Assert.IsFalse(entry.WaitingOnLocation);
        // Even a successful launcher exit cannot prove success after detachment.
        entry.CompleteAttempt(options, 0);
        Assert.AreEqual(UninstallStatus.Unconfirmed, entry.CurrentStatus);
        Assert.IsFalse(entry.IsRunning);
        Assert.IsFalse(entry.CanSkip);
        Assert.IsFalse(queue.AdvanceQueue());
    }

    [TestMethod]
    public void AVerifiedChildCanOutliveTheGracePeriodWithoutDetaching()
    {
        var entry = new BulkUninstallEntry(new ApplicationUninstallerEntry { UninstallerKind = UninstallerType.Msiexec },
            false, UninstallStatus.Uninstalling);
        var options = new BulkUninstallEntry.RunUninstallerOptions(false, false, false, null);
        var count = 0;
        var clock = new Clock();
        entry.WaitForProcesses(options, () => ++count <= 3 ? ProcessWait.Related : ProcessWait.Exited, _ =>
        {
            Assert.IsFalse(entry.CanSkip);
            clock.Minutes += 60;
            return true;
        }, clock);
        entry.CompleteAttempt(options, 0);
        Assert.AreEqual(4, count);
        Assert.AreEqual(UninstallStatus.Completed, entry.CurrentStatus);
    }

    [TestMethod]
    public void AShortLivedLocationMatchClearsTheWaitReasonNormally()
    {
        var entry = new BulkUninstallEntry(new ApplicationUninstallerEntry(), false, UninstallStatus.Uninstalling);
        var options = new BulkUninstallEntry.RunUninstallerOptions(false, false, false, null);
        var snapshots = 0;
        var changes = 0;
        entry.Changed += () => changes++;
        entry.WaitForProcesses(options, () => ++snapshots == 1 ? ProcessWait.SameDirectory : ProcessWait.Exited,
            _ => true, new Clock());
        Assert.IsFalse(entry.WaitingOnLocation);
        Assert.IsTrue(changes > 0);
        entry.CompleteAttempt(options, 0);
        Assert.AreEqual(UninstallStatus.Completed, entry.CurrentStatus);
    }
}
