#nullable enable
using System.Windows.Forms;
using BulkCrapUninstaller.Forms;
using BulkCrapUninstaller.Functions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Uninstaller;

namespace BulkCrapUninstallerTests;

[STATestClass]
[TestCategory("P2Regression")]
[TestCategory("BCU-31")]
public sealed class BatchRestartTests
{
    [TestMethod]
    [DataRow("active")]
    [DataRow("draining")]
    [DataRow("finished")]
    public void ASettingsChangeInTheProgressWindowLeavesTrackingAndFollowUpWorkIntact(string state)
    {
        var done = state == "finished";
        var app = new ApplicationUninstallerEntry();
        var first = new BulkUninstallEntry(app, false, done ? UninstallStatus.Completed : UninstallStatus.Uninstalling);
        var next = new BulkUninstallEntry(app, false, done ? UninstallStatus.Completed : UninstallStatus.Waiting);
        using var task = UninstallManager.CreateBulkUninstallTask([first, next], new(false, false, false));
        if (done) task.RunToCompletion();
        if (state == "draining") task.Aborted = true;
        var restarts = 0;
        var deferred = 0;
        var guard = new ExitGuard(() => true, () => restarts++);
        using var window = new UninstallProgressWindow(task, _ => Assert.Fail(), _ => false, guard);
        var closing = new FormClosingEventArgs(CloseReason.ApplicationExitCall, false);
        window.HandleClosing(closing);
        Assert.AreEqual(!done, closing.Cancel);
        SettingsWindow.RequestRestart(true, guard, () => true, () => deferred++);
        Assert.AreEqual(0, restarts);
        Assert.AreEqual(1, deferred);
        Assert.AreEqual(done, task.Finished);
        Assert.AreEqual(!done, first.IsRunning);
        Assert.AreEqual(done ? UninstallStatus.Completed : UninstallStatus.Waiting, next.CurrentStatus);
        Assert.AreEqual(state == "draining", task.Aborted);
    }

    [TestMethod]
    public void OutsideABatchOnlyAnAcceptedRequestCanRestart()
    {
        var restarts = 0;
        var guard = new ExitGuard(() => true, () => restarts++);
        SettingsWindow.RequestRestart(false, guard, () => false, () => Assert.Fail());
        SettingsWindow.RequestRestart(false, guard, () => true, () => Assert.Fail());
        Assert.AreEqual(1, restarts);
    }
}
