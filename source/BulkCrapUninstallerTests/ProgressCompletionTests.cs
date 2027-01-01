#nullable enable
using System;
using System.Linq;
using BulkCrapUninstaller.Forms;
using BulkCrapUninstaller.Functions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ModelList;
using UninstallTools;
using UninstallTools.Uninstaller;

namespace BulkCrapUninstallerTests;

[STATestClass]
[TestCategory("P2Regression")]
[TestCategory("BCU-37")]
public sealed class ProgressCompletionTests
{
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ACompletionDuringRowRenderingAndAQueuedRefreshProduceOnlyOneNotificationPerRun(bool failed)
    {
        var app = new ApplicationUninstallerEntry
        {
            UninstallString = "fixture.exe", QuietUninstallString = "fixture.exe /s", DisplayName = "fixture"
        };
        var entry = new BulkUninstallEntry(app, true, failed ? UninstallStatus.Failed : UninstallStatus.Completed);
        using var task = UninstallManager.CreateBulkUninstallTask([entry], new(true, false, false));
        var notifications = 0;
        var prompts = 0;
        var actions = new ProgressActions
        {
            Completed = _ => notifications++,
            Retry = (_, names) =>
            {
                Assert.AreEqual("fixture", names.Single());
                prompts++;
                return false;
            }
        };
        using var window = new UninstallProgressWindow(task, _ => Assert.Fail(), _ => false,
            new ExitGuard(() => false, () => Assert.Fail()), actions);
        var list = window.Controls.Find("objectListView1", true).OfType<ModelListView<BulkUninstallEntry>>().Single();
        var duringRender = false;
        list.ViewChanged += (_, _) =>
        {
            if (duringRender) return;
            duringRender = true;
            task.RunToCompletion();
        };
        window.RefreshProgress();
        Assert.IsTrue(duringRender);
        window.RefreshProgress();
        Assert.AreEqual(failed ? 1 : 0, prompts);
        Assert.AreEqual(1, notifications);

        task.RunToCompletion();
        window.RefreshProgress();
        window.RefreshProgress();
        Assert.AreEqual(failed ? 2 : 0, prompts);
        Assert.AreEqual(2, notifications);
    }

    [TestMethod]
    public void NestedRefreshDuringTheRetryDialogCannotPromptTwice()
    {
        var entry = new BulkUninstallEntry(new ApplicationUninstallerEntry
        {
            DisplayName = "fixture", UninstallString = "fixture.exe", QuietUninstallString = "fixture.exe /s"
        },
            true, UninstallStatus.Failed);
        using var task = UninstallManager.CreateBulkUninstallTask([entry], new(true, false, false));
        task.RunToCompletion();
        var count = 0;
        var notifications = 0;
        using var window = new UninstallProgressWindow(task, _ => Assert.Fail(), _ => false,
            new ExitGuard(() => false, () => Assert.Fail()), new ProgressActions
            {
                Completed = _ => notifications++,
                Retry = (owner, _) =>
                {
                    if (++count == 1) ((UninstallProgressWindow)owner).RefreshProgress();
                    return false;
                }
            });
        window.RefreshProgress();
        Assert.AreEqual(1, count);
        Assert.AreEqual(1, notifications);
    }
}
