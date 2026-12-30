#nullable enable
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Uninstaller;

namespace BulkCrapUninstallerTests;

[TestClass]
[TestCategory("P2Regression")]
[TestCategory("BCU-17")]
public sealed class DispatchModeTests
{
    private static BulkUninstallEntry Entry(UninstallerType kind, bool quiet, UninstallStatus status) =>
        new(new ApplicationUninstallerEntry
        {
            UninstallString = "fixture.exe", QuietUninstallString = quiet ? "fixture.exe /S" : null,
            UninstallerKind = kind
        }, quiet, status);

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnInteractiveSwitchOnEitherSideOfSelectionCannotBypassTheLimit(bool late)
    {
        var running = Entry(UninstallerType.Nsis, false, UninstallStatus.Uninstalling);
        var waiting = Entry(UninstallerType.InnoSetup, true, UninstallStatus.Waiting);
        using var queue = UninstallManager.CreateBulkUninstallTask([running, waiting], new(true, true, false));
        queue.ConcurrentUninstallerCount = 2;
        queue.OneLoudLimit = true;
        if (!late) Assert.IsTrue(waiting.TryQueueInteractive());
        Assert.IsTrue(queue.AdvanceQueue(candidate =>
        {
            if (late) Assert.IsTrue(candidate.TryQueueInteractive());
        }));
        Assert.IsFalse(waiting.IsSilentPossible);
        Assert.AreEqual(UninstallStatus.Waiting, waiting.CurrentStatus);
        Assert.IsTrue(running.IsRunning);
        running.CompleteAttempt(new(false, true, true, queue), 0);
        Assert.IsTrue(queue.AdvanceQueue());
        Assert.AreEqual(UninstallStatus.Completed, waiting.CurrentStatus);
        Assert.IsFalse(waiting.TryQueueInteractive());
    }

    [TestMethod]
    [DataRow(true, true, true)]
    [DataRow(true, false, false)]
    [DataRow(false, true, false)]
    public void AdmissionUsesTheActualQuietCommand(bool preferQuiet, bool hasQuietCommand, bool admitted)
    {
        var running = Entry(UninstallerType.Nsis, false, UninstallStatus.Uninstalling);
        var waiting = Entry(UninstallerType.InnoSetup, hasQuietCommand, UninstallStatus.Waiting);
        waiting.IsSilentPossible = true;
        using var queue = UninstallManager.CreateBulkUninstallTask([running, waiting], new(preferQuiet, true, false));
        queue.ConcurrentUninstallerCount = 2;
        Assert.IsTrue(queue.AdvanceQueue());
        Assert.AreEqual(admitted ? UninstallStatus.Completed : UninstallStatus.Waiting, waiting.CurrentStatus);
    }

    [TestMethod]
    public void ABlockedCandidateDoesNotStarveAnIndependentSilentCommand()
    {
        var running = Entry(UninstallerType.Nsis, false, UninstallStatus.Uninstalling);
        var blocked = Entry(UninstallerType.InnoSetup, true, UninstallStatus.Waiting);
        var quiet = Entry(UninstallerType.SimpleDelete, true, UninstallStatus.Waiting);
        using var queue = UninstallManager.CreateBulkUninstallTask([running, blocked, quiet], new(true, true, false));
        queue.ConcurrentUninstallerCount = 2;
        Assert.IsTrue(queue.AdvanceQueue(candidate =>
        {
            if (candidate == blocked) Assert.IsTrue(candidate.TryQueueInteractive());
        }));
        Assert.AreEqual(UninstallStatus.Waiting, blocked.CurrentStatus);
        Assert.AreEqual(UninstallStatus.Completed, quiet.CurrentStatus);
    }

    [TestMethod]
    public void ARunningAttemptCannotBeRelabelledToBypassTheLimit()
    {
        var running = Entry(UninstallerType.Nsis, false, UninstallStatus.Uninstalling);
        running.UninstallerEntry.QuietUninstallString = "fixture.exe /S";
        running.IsSilentPossible = true;
        Assert.IsFalse(running.IsSilentPossible);
        Assert.IsFalse(running.TryQueueInteractive());
        var waiting = Entry(UninstallerType.InnoSetup, false, UninstallStatus.Waiting);
        using var queue = UninstallManager.CreateBulkUninstallTask([running, waiting], new(true, true, false));
        queue.ConcurrentUninstallerCount = 2;
        Assert.IsTrue(queue.AdvanceQueue());
        Assert.AreEqual(UninstallStatus.Waiting, waiting.CurrentStatus);
        queue.OneLoudLimit = false;
        Assert.IsTrue(queue.AdvanceQueue());
        Assert.AreEqual(UninstallStatus.Completed, waiting.CurrentStatus);
    }
}
