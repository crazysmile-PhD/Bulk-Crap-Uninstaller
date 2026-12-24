using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Junk;
using UninstallTools.Junk.Finders.Drive;
using UninstallTools.Uninstaller;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class UninstallScanContextTests
{
    private static ApplicationUninstallerEntry Registered(string name, string location) => new()
    {
        DisplayName = name,
        InstallLocation = location,
        IsRegistered = true,
        RegistryPath = @"HKEY_CURRENT_USER\Software\BCU-Test\" + name,
        UninstallerKind = UninstallerType.Msiexec
    };

    private static BulkUninstallEntry TaskEntry(ApplicationUninstallerEntry app, UninstallStatus status, bool finishCompleted = true)
    {
        var entry = new BulkUninstallEntry(app, false, status);
        if (status == UninstallStatus.Completed && finishCompleted) entry.ForceFinished();
        return entry;
    }

    [TestMethod]
    public void FreshInventoryStillProtectsSharedLeftoversOfAnUnselectedPortableApp()
    {
        var directory = Directory.CreateTempSubdirectory("bcu-context-");
        try
        {
            var first = Registered("first", directory.FullName);
            var other = Registered("still-installed", Path.Combine(directory.Parent!.FullName, "unrelated"));
            var context = new[] { other };
            Assert.IsTrue(JunkManager.CanReviewCompleted(TaskEntry(first, UninstallStatus.Completed)));
            var scanner = new InstallLocationScanner(Array.Empty<string>());
            scanner.Setup(context);
            var candidate = scanner.FindJunk(first).Single();
            Assert.IsTrue(candidate.Confidence.GetRawConfidence() >= 0,
                "The second removed app must not make the shared leftover appear still used.");

            var stillInstalledPortable = new ApplicationUninstallerEntry
                { DisplayName = "portable", InstallLocation = directory.FullName, IsRegistered = false };
            context = [other, stillInstalledPortable];
            scanner.Setup(context);
            candidate = scanner.FindJunk(first).Single();
            Assert.IsTrue(candidate.Confidence.GetRawConfidence() < 0,
                "An unselected, unregistered app must still protect the directory it uses.");
        }
        finally { directory.Delete(true); }
    }

    [TestMethod]
    public void OnlyCompletedOrdinaryAppsWithNoRemainingRegistrationAreEligible()
    {
        var removed = Registered("removed", @"C:\Shared");
        var installed = Registered("installed", @"C:\Shared");
        installed.RegistryPath = @"HKEY_CURRENT_USER\Software";
        var store = Registered("store", @"C:\Shared");
        store.UninstallerKind = UninstallerType.Steam;
        var portable = new ApplicationUninstallerEntry { InstallLocation = @"C:\Shared" };
        var task = new[] { TaskEntry(removed, UninstallStatus.Completed), TaskEntry(installed, UninstallStatus.Completed),
            TaskEntry(removed, UninstallStatus.Failed), TaskEntry(store, UninstallStatus.Completed),
            TaskEntry(removed, UninstallStatus.Skipped), TaskEntry(portable, UninstallStatus.Completed) };
        var eligible = task.Where(JunkManager.CanReviewCompleted).ToArray();
        CollectionAssert.AreEqual(new[] { task[0], task[5] }, eligible);
        Assert.IsNull(installed.ReadRegistration(() => throw new UnauthorizedAccessException()));
    }

    [TestMethod]
    public void InvalidRegistryPathIsNotTreatedAsConfirmedRemoval()
    {
        var app = Registered("invalid", @"C:\Shared");
        app.RegistryPath = "invalid-root\\path";
        Assert.IsFalse(JunkManager.CanReviewCompleted(TaskEntry(app, UninstallStatus.Completed)));
    }

    [TestMethod]
    public void ManualCleanupRequiresFinishedEntriesAndNoRunningWorker()
    {
        var complete = Registered("complete", @"C:\Shared");
        var incomplete = Registered("incomplete", @"C:\Shared");
        var running = Registered("running", @"C:\Shared");
        var waiting = Registered("waiting", @"C:\Shared");
        var completedEntry = TaskEntry(complete, UninstallStatus.Completed);
        var incompleteEntry = TaskEntry(incomplete, UninstallStatus.Completed, false);
        var runningEntry = TaskEntry(running, UninstallStatus.Completed);
        var waitingEntry = TaskEntry(waiting, UninstallStatus.Waiting);
        var task = new[] { completedEntry, incompleteEntry, runningEntry, waitingEntry };
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var worker = new Thread(() => { started.Set(); release.Wait(); }) { IsBackground = true };
        typeof(BulkUninstallEntry).GetField("_worker", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(runningEntry, worker);
        try
        {
            worker.Start();
            Assert.IsTrue(started.Wait(TimeSpan.FromSeconds(5)));
            CollectionAssert.AreEqual(new[] { completedEntry }, task.Where(JunkManager.CanReviewCompleted).ToArray());
        }
        finally
        {
            release.Set();
            worker.Join(TimeSpan.FromSeconds(5));
        }
    }
}
