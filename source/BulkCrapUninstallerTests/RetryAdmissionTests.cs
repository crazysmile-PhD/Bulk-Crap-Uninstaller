using BulkCrapUninstaller.Forms;
using BulkCrapUninstaller.Functions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Uninstaller;

namespace BulkCrapUninstallerTests;

[STATestClass]
[TestCategory("BCU-76")]
public sealed class RetryAdmissionTests
{
    [TestMethod]
    [DataRow("approved")]
    [DataRow("aborted")]
    [DataRow("disposed")]
    [DataRow("new run")]
    [DataRow("mode changed")]
    public void ReturningFromTheProcessCheckQueuesOnlyCurrentRetries(string change)
    {
        var app = new ApplicationUninstallerEntry
        {
            DisplayName = "Fixture", UninstallString = "fixture.exe", QuietUninstallString = "fixture.exe /S"
        };
        var row = new BulkUninstallEntry(app, true, UninstallStatus.Uninstalling);
        row.CompleteAttempt(new(false, true, false, null), 5);
        using var task = UninstallManager.CreateBulkUninstallTask([row], new(true, false, false));
        task.RunToCompletion();
        // Even a broken retry path must never dispatch an uninstaller in this test.
        row.Changed += task.Dispose;
        var checks = 0;
        using var window = new UninstallProgressWindow(task, _ => Assert.Fail(), _ =>
        {
            checks++;
            switch (change)
            {
                case "aborted": task.Aborted = true; break;
                case "disposed": task.Dispose(); break;
                case "new run": task.RunToCompletion(); break;
                case "mode changed": app.UninstallerKind = UninstallerType.StoreApp; break;
            }
            return true;
        }, new ExitGuard(() => false, () => Assert.Fail()), new ProgressActions
        {
            Retry = (_, _) => true,
            Completed = _ => { }
        });
        window.RefreshProgress();
        Assert.AreEqual(1, checks);
        var accepted = change == "approved";
        Assert.AreEqual(accepted ? UninstallStatus.Waiting : UninstallStatus.Failed, row.CurrentStatus);
        Assert.AreEqual(!accepted, row.Finished);
        Assert.AreEqual(!accepted, row.IsSilentPossible);
    }
}
