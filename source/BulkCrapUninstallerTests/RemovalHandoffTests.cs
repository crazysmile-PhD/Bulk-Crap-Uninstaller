using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Klocman;
using Klocman.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Uninstaller;
using UniversalUninstaller;

namespace BulkCrapUninstallerTests;

[STATestClass]
[TestCategory("ReauditRegression")]
[TestCategory("BCU-02")]
public sealed class RemovalHandoffTests
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("bcu-removal-handoff-");

    [TestCleanup]
    public void Cleanup()
    {
        if (Directory.Exists(_root.FullName)) _root.Delete(true);
    }

    [TestMethod]
    [DataRow(CloseReason.WindowsShutDown, 0)]
    [DataRow(CloseReason.WindowsShutDown, 1)]
    [DataRow(CloseReason.FormOwnerClosing, 0)]
    [DataRow(CloseReason.FormOwnerClosing, 1)]
    [DataRow(CloseReason.UserClosing, 0)]
    [DataRow(CloseReason.UserClosing, 1)]
    public void ClosingDuringAnAttemptCannotMaskPartialRemoval(CloseReason reason, int removed)
    {
        File.WriteAllBytes(Path.Combine(_root.FullName, "a.tmp"), []);
        File.WriteAllBytes(Path.Combine(_root.FullName, "b.tmp"), []);
        var plan = FolderRemoval.Review(_root.FullName);
        plan.Root.Select(false);
        foreach (var item in plan.Entries.Skip(1)) item.Select(true);
        var attempt = new UninstallSelection.RemovalAttempt(plan);
        using var reached = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var done = new ManualResetEventSlim();
        using var dialog = LoadingDialog.Show(null, "Test", progress =>
        {
            try
            {
                attempt.Run((count, total) =>
                {
                    if (count == removed)
                    {
                        reached.Set();
                        if (!release.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException();
                    }
                    progress.Report(count, total);
                }, progress.CancellationToken);
            }
            finally { done.Set(); }
        });
        int? early;
        try
        {
            WaitFor(() => reached.IsSet);
            var closing = new FormClosingEventArgs(reason, false);
            dialog.CancelOnClose(closing);
            Assert.AreEqual(reason == CloseReason.UserClosing, closing.Cancel);
            if (!closing.Cancel) dialog.Dispose();
            early = attempt.Result;
            Assert.AreEqual(removed, plan.RemovedCount);
        }
        finally
        {
            release.Set();
            WaitFor(() => done.IsSet && dialog.IsDisposed);
        }
        Assert.AreEqual(removed, plan.RemovedCount);
        Assert.AreEqual(2 - removed, _root.GetFiles().Length);
        Assert.AreEqual(removed == 0 ? 1 : FolderRemoval.PartialExitCode, attempt.Result);
        Assert.IsInstanceOfType<OperationCanceledException>(dialog.Error);
        var code = UninstallSelection.RemovalExitCode(reason == CloseReason.UserClosing ? attempt.Result : early, dialog.Error);
        var row = new BulkUninstallEntry(new ApplicationUninstallerEntry { UninstallerKind = UninstallerType.SimpleDelete },
            false, UninstallStatus.Uninstalling);
        row.CompleteAttempt(new(false, false, false, null), code);
        Assert.AreEqual(removed == 0 ? UninstallStatus.Skipped : UninstallStatus.Unconfirmed, row.CurrentStatus);
    }

    [TestMethod]
    public void LateCancellationDoesNotDowngradeACompleteRemoval()
    {
        var attempt = new UninstallSelection.RemovalAttempt(FolderRemoval.Review(_root.FullName));
        attempt.Run((_, _) => { }, CancellationToken.None);
        Assert.AreEqual(0, UninstallSelection.RemovalExitCode(attempt.Result, new OperationCanceledException()));
        Assert.IsFalse(Directory.Exists(_root.FullName));
    }

    private static void WaitFor(Func<bool> condition)
    {
        Assert.IsTrue(SpinWait.SpinUntil(() =>
        {
            Application.DoEvents();
            return condition();
        }, TimeSpan.FromSeconds(10)));
    }
}
