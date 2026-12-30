#nullable enable
using System;
using System.Linq;
using BulkCrapUninstaller.Forms;
using BulkCrapUninstaller.Functions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Uninstaller;

namespace BulkCrapUninstallerTests;

[STATestClass]
[TestCategory("P2Regression")]
[TestCategory("BCU-26")]
public sealed class ManualReviewProgressTests
{
    [TestMethod]
    [DataRow("simulate")]
    [DataRow("cancel")]
    [DataRow("manual")]
    [DataRow("rejected")]
    [DataRow("throw")]
    public void ReturningToACompletedBatchKeepsTheTerminalDisplayWithoutReplayingEffects(string path)
    {
        var entry = new BulkUninstallEntry(new ApplicationUninstallerEntry { DisplayName = "Example" },
            false, path == "manual" ? UninstallStatus.Failed : UninstallStatus.Completed);
        using var task = UninstallManager.CreateBulkUninstallTask([entry], new(false, path == "simulate", false));
        task.RunToCompletion();
        var calls = 0;
        var notifications = 0;
        using var window = new UninstallProgressWindow(task, selected =>
        {
            calls++;
            Assert.AreSame(entry, selected.Single());
            if (path == "rejected") return;
            Assert.IsTrue(task.WithQueuePaused(() =>
            {
                if (path == "manual") entry.ForceFinished();
                if (path == "throw") throw new OperationCanceledException();
            }));
        }, _ => false, new ExitGuard(() => false, () => Assert.Fail()),
            new ProgressActions { Completed = _ => notifications++ });
        window.RefreshProgress();
        var close = window.Controls.Find("buttonClose", true).Single();
        var label = window.Controls.Find("label1", true).Single();
        var expected = (close.Text, label.Text);
        if (path == "throw") Assert.Throws<OperationCanceledException>(() => window.ReviewSelection([entry]));
        else window.ReviewSelection([entry]);
        Assert.AreEqual(path == "simulate" ? 0 : 1, calls);
        Assert.IsTrue(task.Finished);
        Assert.IsTrue(close.Enabled);
        Assert.AreEqual(expected, (close.Text, label.Text));
        Assert.AreEqual(1, notifications);
        Assert.AreEqual(path != "simulate", window.Controls.Find("checkBoxFinishSleep", true).Single().Enabled);
    }
}
