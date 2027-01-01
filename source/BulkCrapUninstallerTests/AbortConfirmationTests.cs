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
[TestCategory("BCU-33")]
public sealed class AbortConfirmationTests
{
    [TestMethod]
    [DataRow(true, true)]
    [DataRow(false, true)]
    [DataRow(false, false)]
    public void FinishingDuringThePromptCannotTurnSuccessIntoAnAbort(bool renderWhileOpen, bool accept)
    {
        var entry = new BulkUninstallEntry(new ApplicationUninstallerEntry(), false, UninstallStatus.Completed);
        using var task = UninstallManager.CreateBulkUninstallTask([entry], new(false, false, false));
        var notifications = 0;
        using var window = new UninstallProgressWindow(task, _ => Assert.Fail(), _ => false,
            new ExitGuard(() => false, () => Assert.Fail()), new ProgressActions
            {
                Completed = _ => notifications++,
                ConfirmStop = owner =>
                {
                    task.RunToCompletion();
                    if (renderWhileOpen) ((UninstallProgressWindow)owner).RefreshProgress();
                    return accept;
                }
            });
        window.HandleClosing(new FormClosingEventArgs(CloseReason.UserClosing, false));
        Assert.IsTrue(task.Finished);
        Assert.IsFalse(task.Aborted);
        Assert.IsTrue(UninstallProgressWindow.BatchSucceeded(task));
        Assert.IsTrue(window.Controls.Find("buttonClose", true).Single().Enabled);
        Assert.AreEqual(1, notifications);
        var closing = new FormClosingEventArgs(CloseReason.UserClosing, false);
        window.HandleClosing(closing);
        Assert.IsFalse(closing.Cancel);
    }

    [TestMethod]
    public void AConfirmedActiveAbortWaitsForTheRunningEntry()
    {
        var entry = new BulkUninstallEntry(new ApplicationUninstallerEntry(), false, UninstallStatus.Uninstalling);
        using var task = UninstallManager.CreateBulkUninstallTask([entry], new(false, true, false));
        using var window = new UninstallProgressWindow(task, _ => Assert.Fail(), _ => false,
            new ExitGuard(() => false, () => Assert.Fail()), new ProgressActions
            {
                Completed = _ => Assert.Fail(), ConfirmStop = _ => true
            });
        var closing = new FormClosingEventArgs(CloseReason.UserClosing, false);
        window.HandleClosing(closing);
        Assert.IsTrue(closing.Cancel);
        Assert.IsTrue(task.Aborted);
        Assert.IsFalse(task.Finished);
        Assert.IsTrue(entry.IsRunning);
        Assert.IsFalse(window.Controls.Find("buttonClose", true).Single().Enabled);
    }

    [TestMethod]
    public void ApprovalFromAnEarlierRunCannotCancelTheNextOne()
    {
        var row = new BulkUninstallEntry(new ApplicationUninstallerEntry(), false, UninstallStatus.Completed);
        using var task = UninstallManager.CreateBulkUninstallTask([row], new(false, true, false));
        task.RunToCompletion();
        var original = task.CurrentRun;
        Assert.IsFalse(task.TryAbort(original));
        task.RunToCompletion();
        Assert.AreNotEqual(original, task.CurrentRun);
        Assert.IsFalse(task.TryAbort(original));
        Assert.IsFalse(task.Aborted);
    }
}
