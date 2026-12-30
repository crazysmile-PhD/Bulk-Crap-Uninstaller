using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Klocman.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class LoadingDialogCancellationTests
{
    [STATestMethod]
    public void CancellationKeepsDialogOpenUntilWorkerReturns() => VerifyCancellation(true);

    [STATestMethod]
    public void LateCancellationIsNotLostWhenWorkerReturnsNormally() => VerifyCancellation(false);

    private static void VerifyCancellation(bool workerChecksAbort)
    {
        if (!Environment.UserInteractive) Assert.Inconclusive("An interactive Windows desktop is required.");
        using var ready = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        LoadingProgress? controller = null;
        var remainedVisible = false;
        var cancelRequested = false;
        using var timer = new System.Windows.Forms.Timer { Interval = 50 };
        timer.Tick += (_, _) =>
        {
            if (!ready.IsSet) return;
            var dialog = Application.OpenForms.OfType<LoadingDialog>().FirstOrDefault();
            if (dialog == null) return;
            timer.Stop();
            dialog.Close();
            remainedVisible = dialog.Visible;
            cancelRequested = controller?.CancellationToken.IsCancellationRequested == true;
            release.Set();
        };
        timer.Start();
        var result = LoadingDialog.ShowDialog(null, "Test", value =>
        {
            controller = value;
            ready.Set();
            if (!release.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException();
            if (workerChecksAbort && value.CancellationToken.IsCancellationRequested) throw new OperationCanceledException();
        });
        Assert.IsTrue(remainedVisible, "The dialog closed before its worker finished.");
        Assert.IsTrue(cancelRequested);
        Assert.IsInstanceOfType<OperationCanceledException>(result);
    }

    [STATestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void CancellationBeforeReadinessSkipsActionAndEndsWorker(bool disposeBeforeStart)
    {
        if (!Environment.UserInteractive) Assert.Inconclusive("An interactive Windows desktop is required.");
        var ran = false;
        using var dialog = LoadingDialog.Show(null, "Test", _ => ran = true);
        if (disposeBeforeStart) dialog.Dispose();
        else dialog.Close();
        Application.DoEvents();

        Assert.IsFalse(ran);
        Assert.IsTrue(dialog.IsDisposed);
        Assert.IsInstanceOfType<OperationCanceledException>(dialog.Error);
    }

    [TestMethod]
    public void ProgressCoalescesBothLevelsAndStopsAcceptingWorkOnCancellation()
    {
        using var stop = new CancellationTokenSource();
        var progress = new LoadingProgress(stop.Token);
        for (var i = 0; i <= 10_000; i++) progress.Report(i, 10_000, "scan", 2, 5, "files");
        Assert.AreEqual(new ProgressUpdate(10_000, 10_000, "scan", 2, 5, "files"), progress.TakeLatest());
        Assert.IsNull(progress.TakeLatest());
        stop.Cancel();
        Assert.Throws<OperationCanceledException>(() => progress.Report(2, 5));
    }

    private static void PumpUntil(Func<bool> finished)
    {
        var elapsed = Stopwatch.StartNew();
        while (!finished() && elapsed.Elapsed < TimeSpan.FromSeconds(10))
        {
            Application.DoEvents();
            Thread.Sleep(1);
        }
    }

    [STATestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void ModelessResultIsFinalWhenFormClosedRuns(bool requestClose, bool fail)
    {
        if (!Environment.UserInteractive) Assert.Inconclusive("An interactive Windows desktop is required.");
        var failure = new InvalidOperationException("Synthetic failure");
        LoadingDialog? dialog = null;
        dialog = LoadingDialog.Show(null, "Test", _ =>
        {
            if (requestClose)
            {
                Assert.IsNotNull(dialog);
                dialog.BeginInvoke(new Action(dialog.Close));
            }
            if (fail) throw failure;
        });
        using (dialog)
        {
            Exception? result = null;
            var closed = false;
            dialog.FormClosed += (_, _) =>
            {
                result = dialog.Error;
                closed = true;
            };
            PumpUntil(() => closed);

            Assert.IsTrue(closed, "The dialog did not finish.");
            if (fail) Assert.AreSame(failure, result);
            else if (requestClose) Assert.IsInstanceOfType<OperationCanceledException>(result);
            else Assert.IsNull(result);
        }
    }

    [STATestMethod]
    [TestCategory("P2Regression")]
    [TestCategory("BCU-32")]
    [DataRow(CloseReason.UserClosing)]
    [DataRow(CloseReason.FormOwnerClosing)]
    [DataRow(CloseReason.WindowsShutDown)]
    [DataRow(CloseReason.ApplicationExitCall)]
    [DataRow(CloseReason.TaskManagerClosing)]
    public void AnInterruptedWorkerNeverReportsSuccess(CloseReason reason)
    {
        using var ready = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var done = new ManualResetEventSlim();
        using var dialog = LoadingDialog.Show(null, "Test", progress =>
        {
            ready.Set();
            try
            {
                if (!release.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException();
                progress.CancellationToken.ThrowIfCancellationRequested();
            }
            finally { done.Set(); }
        });
        Exception? early;
        try
        {
            PumpUntil(() => ready.IsSet);
            Assert.IsTrue(ready.IsSet);
            var closing = new FormClosingEventArgs(reason, false);
            dialog.CancelOnClose(closing);
            Assert.AreEqual(reason == CloseReason.UserClosing, closing.Cancel);
            if (!closing.Cancel) dialog.Dispose();
            early = dialog.Error;
        }
        finally
        {
            release.Set();
            PumpUntil(() => done.IsSet && dialog.IsDisposed);
        }
        Assert.IsTrue(done.IsSet);
        Assert.IsInstanceOfType<OperationCanceledException>(early);
        Assert.IsInstanceOfType<OperationCanceledException>(dialog.Error);
    }

    [STATestMethod]
    [TestCategory("P2Regression")]
    [TestCategory("BCU-32")]
    public void OnlyACompletedWorkerCanCommitSuccess()
    {
        using var dialog = LoadingDialog.Show(null, "Test", _ => { });
        var pending = dialog.Error;
        PumpUntil(() => dialog.IsDisposed);
        Assert.IsTrue(dialog.IsDisposed);
        Assert.IsInstanceOfType<OperationCanceledException>(pending);
        Assert.IsNull(dialog.Error);
    }
}
