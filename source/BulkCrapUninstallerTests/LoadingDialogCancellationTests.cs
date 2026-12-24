using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Klocman.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BulkCrapUninstallerTests;

[TestClass]
public class LoadingDialogCancellationTests
{
    [TestMethod]
    public void CancellationKeepsDialogOpenUntilWorkerReturns() => VerifyCancellation(true);

    [TestMethod]
    public void LateCancellationIsNotLostWhenWorkerReturnsNormally() => VerifyCancellation(false);

    private static void VerifyCancellation(bool workerChecksAbort)
    {
        if (!Environment.UserInteractive) Assert.Inconclusive("An interactive Windows desktop is required.");
        using var ready = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        Exception failure = null, result = null;
        LoadingDialogInterface controller = null;
        var remainedVisible = false;
        var cancelRequested = false;
        var thread = new Thread(() =>
        {
            try
            {
                using var timer = new System.Windows.Forms.Timer { Interval = 50 };
                timer.Tick += (_, _) =>
                {
                    if (!ready.IsSet) return;
                    var dialog = Application.OpenForms.OfType<LoadingDialog>().FirstOrDefault();
                    if (dialog == null) return;
                    timer.Stop();
                    dialog.Close();
                    remainedVisible = dialog.Visible;
                    cancelRequested = controller.Abort && controller.CancellationToken.IsCancellationRequested;
                    release.Set();
                };
                timer.Start();
                result = LoadingDialog.ShowDialog(null, "Test", value =>
                {
                    controller = value;
                    ready.Set();
                    if (!release.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException();
                    if (workerChecksAbort && value.Abort) throw new OperationCanceledException();
                }, waitForWorkOnCancel: true);
            }
            catch (Exception ex) { failure = ex; }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(20)), "The dialog did not finish.");
        Assert.IsNull(failure);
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
        // A readiness regression must not strand a foreground thread in the test runner.
        var worker = (Thread)typeof(LoadingDialog).GetField("_workThread", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(dialog)!;
        worker.IsBackground = true;
        if (disposeBeforeStart) dialog.Dispose();

        dialog.StartWork(waitForWorkOnCancel: true);
        if (!disposeBeforeStart) dialog.Close(); // No UI messages have been pumped for the worker yet.
        // A managed thread may report IsAlive == false just before its OS handle signals.
        // Pump until the same completion condition we assert, with the usual 10s deadline.
        PumpUntil(() => worker.Join(0));

        Assert.IsTrue(worker.Join(0), "The worker did not stop while waiting for the dialog.");
        Assert.IsFalse(ran);
        Assert.IsTrue(dialog.IsDisposed);
        Assert.IsInstanceOfType<OperationCanceledException>(dialog.Error);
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
        LoadingDialog dialog = null;
        dialog = LoadingDialog.Show(null, "Test", _ =>
        {
            // Queue user cancellation just ahead of the worker's own close.
            if (requestClose) dialog.BeginInvoke(new Action(dialog.Close));
            if (fail) throw failure;
        });
        using (dialog)
        {
            Exception result = null;
            var closed = false;
            dialog.FormClosed += (_, _) =>
            {
                result = dialog.Error;
                closed = true;
            };
            dialog.StartWork(waitForWorkOnCancel: true);
            PumpUntil(() => closed);

            Assert.IsTrue(closed, "The dialog did not finish.");
            if (fail) Assert.AreSame(failure, result);
            else if (requestClose) Assert.IsInstanceOfType<OperationCanceledException>(result);
            else Assert.IsNull(result);
        }
    }
}
