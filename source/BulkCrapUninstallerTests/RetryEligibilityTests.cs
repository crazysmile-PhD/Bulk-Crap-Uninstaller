#nullable enable
using System.Collections.Generic;
using System.Linq;
using BulkCrapUninstaller.Forms;
using BulkCrapUninstaller.Functions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Uninstaller;

namespace BulkCrapUninstallerTests;

[STATestClass]
[TestCategory("ReauditRegression")]
[TestCategory("BCU-76")]
public sealed class RetryEligibilityTests
{
    private static BulkUninstallEntry Failed(string name, string? interactive)
    {
        var app = new ApplicationUninstallerEntry
        {
            DisplayName = name, IsValid = true, UninstallString = interactive, QuietUninstallString = "fixture.exe /S"
        };
        var entry = new BulkUninstallEntry(app, true, UninstallStatus.Uninstalling);
        entry.CompleteAttempt(new(false, true, false, null), 5);
        Assert.AreEqual(UninstallStatus.Failed, entry.CurrentStatus);
        return entry;
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void AQuietFailureIsOfferedOnlyWhenAnInteractiveCommandIsStillAvailable(bool mixed, bool revokedDuringPrompt)
    {
        var items = new List<BulkUninstallEntry> { Failed("Quiet only", null), Failed("Same command", "fixture.exe /S") };
        if (mixed) items.Add(Failed("Interactive", "fixture.exe"));
        using var task = UninstallManager.CreateBulkUninstallTask(items, new(true, false, false));
        task.RunToCompletion();
        var prompts = 0;
        var checks = 0;
        var finished = 0;
        using var window = new UninstallProgressWindow(task, _ => Assert.Fail(), entries =>
        {
            checks++;
            Assert.AreEqual("Interactive", entries.Single().DisplayName);
            return false;
        }, new ExitGuard(() => false, () => Assert.Fail()), new ProgressActions
        {
            Completed = _ => finished++,
            Retry = (_, names) =>
            {
                prompts++;
                Assert.AreEqual("Interactive", names.Single());
                if (revokedDuringPrompt) items[^1].UninstallerEntry.UninstallString = null;
                return true;
            }
        });
        window.RefreshProgress();
        window.RefreshProgress();
        Assert.AreEqual(mixed ? 1 : 0, prompts);
        Assert.AreEqual(mixed && !revokedDuringPrompt ? 1 : 0, checks);
        Assert.AreEqual(1, finished);
        Assert.IsTrue(items.All(x => x.CurrentStatus == UninstallStatus.Failed && x.Finished));
    }
}
