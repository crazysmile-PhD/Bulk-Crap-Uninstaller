using System;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Klocman.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BulkCrapUninstallerTests;

[TestClass]
public class LoadingDialogCancellationTests
{
    [TestMethod]
    public void CancellationKeepsDialogOpenUntilWorkerReturns()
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
                    cancelRequested = controller.Abort;
                    release.Set();
                };
                timer.Start();
                result = LoadingDialog.ShowDialog(null, "Test", value =>
                {
                    controller = value;
                    ready.Set();
                    if (!release.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException();
                    if (value.Abort) throw new OperationCanceledException();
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
}
