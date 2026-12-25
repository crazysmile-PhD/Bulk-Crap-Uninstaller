using UninstallTools.Junk;
using System;
using System.ComponentModel;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Uninstaller;

namespace BulkCrapUninstallerTests;

// Inject completed attempts. No registry reads, native processes or live uninstallers.
[TestClass]
public sealed class BulkUninstallOutcomeTests
{
    private static BulkUninstallEntry Entry(UninstallerType kind, bool quiet = false,
        UninstallStatus status = UninstallStatus.Waiting) =>
        new(new ApplicationUninstallerEntry { UninstallerKind = kind, QuietUninstallString = "synthetic-quiet" },
            quiet, status);

    private static BulkUninstallEntry.RunUninstallerOptions Options(bool simulate = false, bool retry = true) =>
        new(retry, true, simulate, null);

    [TestMethod]
    public void DetachingFromAnActiveLauncherNeverConfirmsCleanupOrQueuesASecondAttempt()
    {
        var active = Entry(UninstallerType.InnoSetup, true, UninstallStatus.Uninstalling);
        Assert.IsTrue(active.CanSkip);
        active.SkipWaiting();
        Assert.IsFalse(active.CanSkip);
        active.CompleteAttempt(Options(), 0);
        Assert.AreEqual(UninstallStatus.Unconfirmed, active.CurrentStatus);
        Assert.IsFalse(active.IsRunning);
        Assert.IsFalse(active.TryQueueInteractive());
        Assert.IsFalse(JunkManager.CanReviewCompleted(active));
    }

    [TestMethod]
    public void ActiveMsiTransactionCannotBeDetachedOrCancelled()
    {
        var active = Entry(UninstallerType.Msiexec, true, UninstallStatus.Uninstalling);
        Assert.IsFalse(active.CanSkip);
        active.SkipWaiting();
        Assert.IsTrue(active.IsRunning);
        active.CompleteAttempt(Options(), 0);
        Assert.AreEqual(UninstallStatus.Completed, active.CurrentStatus);
    }

    [TestMethod]
    public void ARegistrationMustBeKnownAndSuccessfullyReadToProveAbsence()
    {
        var app = new ApplicationUninstallerEntry { IsRegistered = true };
        Assert.IsFalse(app.IsRegistryKeyDefinitelyMissing());
        app.RegistryPath = " ";
        Assert.IsFalse(app.IsRegistryKeyDefinitelyMissing());
        app.RegistryPath = @"HKEY_CURRENT_USER\Software\Example";
        Assert.IsNull(app.ReadRegistration(() => throw new UnauthorizedAccessException()));
        Assert.IsNull(app.ReadRegistration(() => throw new IOException()));
        Assert.IsTrue(app.ReadRegistration(() => null) == false);
        app.IsRegistered = false;
        Assert.IsFalse(app.IsRegistryKeyDefinitelyMissing());
    }

    [TestMethod]
    public void DisappearingRegistrationOrMsiProductIsNotAnUninstallerSuccess()
    {
        foreach (var kind in new[] { UninstallerType.Unknown, UninstallerType.Steam, UninstallerType.Oculus })
        {
            var entry = Entry(kind);
            Assert.IsTrue(entry.FinishIfAlreadyMissing(Options(), true, _ => throw new AssertFailedException()));
            Assert.AreEqual(UninstallStatus.Unconfirmed, entry.CurrentStatus);
            Assert.IsTrue(entry.Finished);
        }

        var msi = Entry(UninstallerType.Msiexec);
        msi.UninstallerEntry.UninstallString = "msiexec.exe /X{12345678-0000-0000-0000-000000000000}";
        Assert.IsFalse(msi.FinishIfAlreadyMissing(Options(), false, _ => throw new AssertFailedException()));
        msi.UninstallerEntry.BundleProviderKey = new Guid("12345678-0000-0000-0000-000000000000");
        Assert.IsFalse(msi.FinishIfAlreadyMissing(Options(), false, _ => false));
        Assert.IsTrue(msi.FinishIfAlreadyMissing(Options(), false, _ => true));
        Assert.AreEqual(UninstallStatus.Unconfirmed, msi.CurrentStatus);
        Assert.IsTrue(msi.Finished);
    }

    [TestMethod]
    [DataRow(UninstallerType.Unknown, 0, UninstallStatus.Completed)]
    [DataRow(UninstallerType.Unknown, 3010, UninstallStatus.Failed)]
    [DataRow(UninstallerType.Unknown, 1223, UninstallStatus.Skipped)]
    [DataRow(UninstallerType.Unknown, -1073741510, UninstallStatus.Skipped)]
    [DataRow(UninstallerType.Msiexec, 1602, UninstallStatus.Skipped)]
    [DataRow(UninstallerType.Msiexec, 1641, UninstallStatus.Completed)]
    [DataRow(UninstallerType.Msiexec, 3010, UninstallStatus.Completed)]
    [DataRow(UninstallerType.Msiexec, 1603, UninstallStatus.Failed)]
    [DataRow(UninstallerType.Chocolatey, 3010, UninstallStatus.Completed)]
    [DataRow(UninstallerType.SimpleDelete, 1, UninstallStatus.Skipped)]
    [DataRow(UninstallerType.Nsis, 1627, UninstallStatus.Failed)]
    public void InteractiveCommandsNeverRetryAutomatically(UninstallerType kind, int code, UninstallStatus expected)
    {
        var item = Entry(kind);
        item.CompleteAttempt(Options(), code);
        Assert.AreEqual(expected, item.CurrentStatus);
        Assert.IsTrue(item.Finished);
        Assert.AreEqual(expected == UninstallStatus.Completed, item.CurrentError == null);
    }

    [TestMethod]
    public void PartialFolderRemovalIsNotRetriedOrOfferedForCleanup()
    {
        var item = Entry(UninstallerType.SimpleDelete, true);
        item.CompleteAttempt(Options(), Klocman.FolderRemoval.PartialExitCode);
        Assert.IsTrue(item.Finished);
        Assert.IsNull(item.CurrentError);
        Assert.AreEqual(UninstallStatus.Unconfirmed, item.CurrentStatus);
        Assert.IsFalse(item.TryQueueInteractive());
        Assert.IsFalse(JunkManager.CanReviewCompleted(item));
    }

    [TestMethod]
    [DataRow(UninstallerType.Steam)]
    [DataRow(UninstallerType.Oculus)]
    public void AClientHandoffIsUnconfirmedAndClientFailuresAreNeverResent(UninstallerType kind)
    {
        foreach (int? code in new int?[] { null, 0, 0x40002001, 59, 1627 })
        {
            var item = Entry(kind, true);
            Assert.IsFalse(item.UseQuietCommand(Options()));
            item.CompleteAttempt(Options(), code);
            Assert.AreEqual(code is 59 or 1627 ? UninstallStatus.Failed : UninstallStatus.Unconfirmed, item.CurrentStatus);
            Assert.IsTrue(item.Finished);
        }
    }

    [TestMethod]
    [DataRow(true, UninstallStatus.Completed)]
    [DataRow(false, UninstallStatus.Unconfirmed)]
    public void SuccessfulExitRequiresARegisteredProductToDisappear(bool missing, UninstallStatus expected)
    {
        var item = Entry(UninstallerType.Unknown, true);
        item.UninstallerEntry.IsRegistered = true;
        item.CompleteAttempt(Options(), 0, registrationMissing: () => missing);
        Assert.AreEqual(expected, item.CurrentStatus);
        Assert.IsTrue(item.Finished);
        Assert.IsFalse(item.TryQueueInteractive());
    }

    [TestMethod]
    [DataRow(true, UninstallStatus.Completed)]
    [DataRow(false, UninstallStatus.Unconfirmed)]
    public void SuccessfulMsiExitRequiresFreshProductState(bool gone, UninstallStatus expected)
    {
        var entry = Entry(UninstallerType.Msiexec);
        var id = Guid.NewGuid();
        entry.UninstallerEntry.BundleProviderKey = id;
        entry.UninstallerEntry.IsRegistered = true;
        Guid? queried = null;
        entry.CompleteAttempt(Options(), 0, registrationMissing: () => true, productMissing: code =>
        {
            queried = code;
            return gone;
        });
        Assert.AreEqual(id, queried);
        Assert.AreEqual(expected, entry.CurrentStatus);
    }

    [TestMethod]
    public void FailedMsiProbeCannotAuthorizeCleanup()
    {
        var entry = Entry(UninstallerType.Msiexec);
        entry.UninstallerEntry.BundleProviderKey = Guid.NewGuid();
        entry.CompleteAttempt(Options(), 0, productMissing: _ => throw new Win32Exception());
        Assert.AreEqual(UninstallStatus.Unconfirmed, entry.CurrentStatus);
        Assert.IsTrue(entry.Finished);
    }

    [TestMethod]
    public void UnreadableRegistrationCannotConfirmSuccessAndDeferredOrSimulatedRemovalsSkipTheRead()
    {
        var item = Entry(UninstallerType.Unknown);
        item.UninstallerEntry.IsRegistered = true; // No readable key path.
        item.CompleteAttempt(Options(), 0);
        Assert.AreEqual(UninstallStatus.Unconfirmed, item.CurrentStatus);
        foreach (var (code, simulate) in new[] { (0, true), (3010, false), (1641, false) })
        {
            var msi = Entry(UninstallerType.Msiexec);
            msi.UninstallerEntry.IsRegistered = true;
            msi.CompleteAttempt(Options(simulate), code, registrationMissing: () => throw new AssertFailedException());
            Assert.AreEqual(UninstallStatus.Completed, msi.CurrentStatus);
        }
    }

    [TestMethod]
    public void MissingProcessOnlyCountsAsSuccessInSimulation()
    {
        var item = Entry(UninstallerType.Unknown);
        item.CompleteAttempt(Options(), null);
        Assert.AreEqual(UninstallStatus.Unconfirmed, item.CurrentStatus);
        Assert.IsFalse(item.TryQueueInteractive());
        var simulated = Entry(UninstallerType.Unknown);
        simulated.CompleteAttempt(Options(simulate: true), null);
        Assert.AreEqual(UninstallStatus.Completed, simulated.CurrentStatus);
    }

    [TestMethod]
    public void AFailedQuietCommandRetriesAtMostOnceAndDoesNotLeaveAStaleError()
    {
        var item = Entry(UninstallerType.Msiexec, true);
        Assert.IsTrue(item.UseQuietCommand(Options()));
        item.CompleteAttempt(Options(), 1603);
        Assert.AreEqual(UninstallStatus.Waiting, item.CurrentStatus);
        Assert.IsFalse(item.Finished);
        item.CompleteAttempt(Options(), 1603);
        Assert.AreEqual(UninstallStatus.Failed, item.CurrentStatus);
        Assert.IsNotNull(item.CurrentError);
        Assert.IsTrue(item.TryQueueInteractive());
        Assert.IsFalse(item.UseQuietCommand(Options()));
        Assert.IsNull(item.CurrentError);
        item.CompleteAttempt(Options(), 0);
        Assert.AreEqual(UninstallStatus.Completed, item.CurrentStatus);
        Assert.IsNull(item.CurrentError);

        var success = Entry(UninstallerType.Msiexec, true);
        success.CompleteAttempt(Options(), 1603);
        success.CompleteAttempt(Options(), 3010);
        Assert.AreEqual(UninstallStatus.Completed, success.CurrentStatus);
        Assert.IsNull(success.CurrentError);
    }

    [TestMethod]
    public void NsisInteractiveRetriesUseTheOriginalRegisteredCommand()
    {
        var item = Entry(UninstallerType.Nsis, true);
        item.CompleteAttempt(Options(retry: false), 1627);
        Assert.AreEqual(UninstallStatus.Failed, item.CurrentStatus);
        Assert.IsTrue(item.TryQueueInteractive());
        Assert.IsFalse(item.UseQuietCommand(Options()));
        item.CompleteAttempt(Options(), 1627);
        Assert.AreEqual(UninstallStatus.Failed, item.CurrentStatus);
        Assert.IsTrue(item.TryQueueInteractive());
        Assert.IsFalse(item.UseQuietCommand(Options()));
        Assert.IsFalse(item.UseQuietCommand(Options(simulate: true)));
        var command = item.UninstallerEntry.UninstallString = @"C:\Example\uninstall.exe";
        Assert.IsNull(item.UninstallerEntry.RunUninstaller(false, simulate: true));
        Assert.AreEqual(command, item.UninstallerEntry.UninstallString);
    }

    [TestMethod]
    public void ACancelledLaunchNeverAutomaticallyRetries()
    {
        var item = Entry(UninstallerType.Msiexec, true);
        item.CompleteAttempt(Options(), null, new FormatException("cancelled", new Win32Exception(1223)));
        Assert.AreEqual(UninstallStatus.Skipped, item.CurrentStatus);
        Assert.IsTrue(item.Finished);
        Assert.IsInstanceOfType<OperationCanceledException>(item.CurrentError);
    }

    [TestMethod]
    public void MixedSelectionOnlyRequeuesEligibleItems()
    {
        foreach (var status in Enum.GetValues<UninstallStatus>())
        {
            var item = Entry(UninstallerType.Unknown, true, status);
            var expected = status is UninstallStatus.Waiting or UninstallStatus.Failed or UninstallStatus.Skipped;
            Assert.AreEqual(expected, item.CanRunInteractively);
            Assert.AreEqual(expected, item.TryQueueInteractive());
            Assert.AreEqual(expected ? UninstallStatus.Waiting : status, item.CurrentStatus);
            Assert.AreEqual(!expected, item.IsSilentPossible);
        }
    }

    [TestMethod]
    public void ManualCompletionClearsAnEarlierErrorAndPreservesUnconfirmedHandoffs()
    {
        var failed = Entry(UninstallerType.Unknown);
        failed.CompleteAttempt(Options(), 5);
        var skipped = Entry(UninstallerType.Unknown);
        skipped.SkipWaiting();
        foreach (var item in new[] { failed, skipped })
        {
            Assert.IsTrue(item.Finished);
            Assert.IsNotNull(item.CurrentError);
            item.ForceFinished();
            Assert.AreEqual(UninstallStatus.Completed, item.CurrentStatus);
            Assert.IsNull(item.CurrentError);
        }
        var vendor = Entry(UninstallerType.Steam, false, UninstallStatus.Unconfirmed);
        vendor.ForceFinished();
        Assert.AreEqual(UninstallStatus.Unconfirmed, vendor.CurrentStatus);
    }
}
