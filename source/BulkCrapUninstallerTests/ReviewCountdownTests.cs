#nullable enable
using System;
using System.Linq;
using System.Windows.Forms;
using BulkCrapUninstaller.Forms;
using BulkCrapUninstaller.Functions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Uninstaller;

namespace BulkCrapUninstallerTests;

[STATestClass]
[TestCategory("P2Regression")]
[TestCategory("BCU-21")]
public sealed class ReviewCountdownTests
{
    private sealed class Clock : TimeProvider
    {
        internal long Seconds { get; set; }
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => TimeSpan.FromSeconds(Seconds).Ticks;
    }

    [TestMethod]
    [DataRow("review")]
    [DataRow("reject")]
    [DataRow("throw")]
    public void AReviewInterruptsAndRestartsTheEntireCountdown(string path)
    {
        var entry = new BulkUninstallEntry(new ApplicationUninstallerEntry(), false, UninstallStatus.Completed);
        using var task = UninstallManager.CreateBulkUninstallTask([entry], new(false, false, false));
        task.RunToCompletion();
        var clock = new Clock();
        var sleep = 0;
        var notifications = 0;
        var calls = 0;
        UninstallProgressWindow? window = null;
        void Tick(int times)
        {
            for (var i = 0; i < times; i++)
            {
                clock.Seconds++;
                window!.TickSleep();
            }
        }
        void Review()
        {
            calls++;
            Tick(40);
            Assert.AreEqual(0, sleep);
            if (path == "throw") throw new OperationCanceledException();
        }
        window = new UninstallProgressWindow(task, _ =>
        {
            if (path == "reject") Review();
            else Assert.IsTrue(task.WithQueuePaused(Review));
        }, _ => false, new ExitGuard(() => false, () => Assert.Fail()), new ProgressActions
        {
            Clock = clock, Sleep = () => sleep++, Completed = _ => notifications++
        });
        using (window)
        {
            window.RefreshProgress();
            var check = window.Controls.Find("checkBoxFinishSleep", true).OfType<CheckBox>().Single();
            check.Checked = true;
            Tick(29);
            if (path == "throw") Assert.Throws<OperationCanceledException>(() => window.ReviewSelection([entry]));
            else window.ReviewSelection([entry]);
            Assert.AreEqual(1, calls);
            Assert.AreEqual(0, sleep);
            Assert.IsTrue(check.Checked);
            Tick(29);
            window.RefreshProgress();
            Assert.AreEqual(0, sleep);
            Tick(1);
            Assert.AreEqual(1, sleep);
            Assert.IsFalse(check.Checked);
            Tick(30);
            Assert.AreEqual(1, sleep);
            Assert.AreEqual(1, notifications);
        }
    }

    [TestMethod]
    public void AQueuePausedByAnExternalReviewIsIneligibleForSleep()
    {
        var entry = new BulkUninstallEntry(new ApplicationUninstallerEntry(), false, UninstallStatus.Completed);
        using var task = UninstallManager.CreateBulkUninstallTask([entry], new(false, false, false));
        task.RunToCompletion();
        Assert.IsTrue(UninstallProgressWindow.BatchSucceeded(task));
        Assert.IsTrue(task.WithQueuePaused(() => Assert.IsFalse(UninstallProgressWindow.BatchSucceeded(task))));
        Assert.IsTrue(UninstallProgressWindow.BatchSucceeded(task));
    }
}
