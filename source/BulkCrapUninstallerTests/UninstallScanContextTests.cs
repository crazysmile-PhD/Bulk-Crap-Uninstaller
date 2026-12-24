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
    public void CompletedRemovedApplicationsDoNotHideTheirSharedLeftovers()
    {
        var directory = Directory.CreateTempSubdirectory("bcu-context-");
        try
        {
            var first = Registered("first", directory.FullName);
            var second = Registered("second", directory.FullName);
            var inventory = new[] { first, second };
            var task = new[] { TaskEntry(first, UninstallStatus.Completed), TaskEntry(second, UninstallStatus.Completed) };
            var context = JunkManager.GetUninstallScanContext(inventory, task, false, _ => true);
            var scanner = new InstallLocationScanner(Array.Empty<string>());
            scanner.Setup(context);
            var candidate = scanner.FindJunk(first).Single();
            Assert.IsTrue(candidate.Confidence.GetRawConfidence() >= 0,
                "The second removed app must not make the shared leftover appear still used.");

            var stillInstalledPortable = new ApplicationUninstallerEntry
                { DisplayName = "portable", InstallLocation = directory.FullName, IsRegistered = false };
            context = JunkManager.GetUninstallScanContext(inventory.Append(stillInstalledPortable), task, false, _ => true);
            scanner.Setup(context);
            candidate = scanner.FindJunk(first).Single();
            Assert.IsTrue(candidate.Confidence.GetRawConfidence() < 0,
                "An unselected, unregistered app must still protect the directory it uses.");
        }
        finally { directory.Delete(true); }
    }

    [TestMethod]
    public void OnlyCompletedOrdinaryAppsWithDefinitelyMissingKeysLeaveContext()
    {
        var removed = Registered("removed", @"C:\Shared");
        var installed = Registered("installed", @"C:\Shared");
        var denied = Registered("denied", @"C:\Shared");
        var failed = Registered("failed", @"C:\Shared");
        var unselected = Registered("unselected", @"C:\Shared");
        var portable = new ApplicationUninstallerEntry { DisplayName = "portable", InstallLocation = @"C:\Shared" };
        var store = Registered("store", @"C:\Shared");
        store.UninstallerKind = UninstallerType.Steam;
        var inventory = new[] { removed, installed, denied, failed, unselected, portable, store };
        var task = new[] { TaskEntry(removed, UninstallStatus.Completed), TaskEntry(installed, UninstallStatus.Completed),
            TaskEntry(denied, UninstallStatus.Completed), TaskEntry(failed, UninstallStatus.Failed),
            TaskEntry(portable, UninstallStatus.Completed), TaskEntry(store, UninstallStatus.Completed) };
        var context = JunkManager.GetUninstallScanContext(inventory, task, false, app =>
            app == denied ? throw new UnauthorizedAccessException() : app != installed);

        CollectionAssert.AreEquivalent(inventory.Where(app => app != removed).ToArray(), context.ToArray());
        var simulation = JunkManager.GetUninstallScanContext(inventory, task, true, _ => throw new AssertFailedException());
        CollectionAssert.AreEqual(inventory, simulation.ToArray());
    }

    [TestMethod]
    public void InvalidRegistryPathIsNotTreatedAsConfirmedRemoval()
    {
        var app = Registered("invalid", @"C:\Shared");
        app.RegistryPath = "invalid-root\\path";
        var context = JunkManager.GetUninstallScanContext(new[] { app },
            new[] { TaskEntry(app, UninstallStatus.Completed) }, false);
        CollectionAssert.AreEqual(new[] { app }, context.ToArray());
    }

    [TestMethod]
    public void ManualCleanupKeepsIncompleteAndStillRunningEntriesAsContext()
    {
        var complete = Registered("complete", @"C:\Shared");
        var incomplete = Registered("incomplete", @"C:\Shared");
        var running = Registered("running", @"C:\Shared");
        var waiting = Registered("waiting", @"C:\Shared");
        var completedEntry = TaskEntry(complete, UninstallStatus.Completed);
        var incompleteEntry = TaskEntry(incomplete, UninstallStatus.Completed, false);
        var runningEntry = TaskEntry(running, UninstallStatus.Completed);
        var waitingEntry = TaskEntry(waiting, UninstallStatus.Waiting);
        var inventory = new[] { complete, incomplete, running, waiting };
        var task = new[] { completedEntry, incompleteEntry, runningEntry, waitingEntry };
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var worker = new Thread(() => { started.Set(); release.Wait(); }) { IsBackground = true };
        typeof(BulkUninstallEntry).GetField("_worker", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(runningEntry, worker);
        try
        {
            worker.Start();
            Assert.IsTrue(started.Wait(TimeSpan.FromSeconds(5)));
            var context = JunkManager.GetUninstallScanContext(inventory, task, false, _ => true);
            CollectionAssert.AreEquivalent(new[] { incomplete, running, waiting }, context.ToArray());
            var simulated = JunkManager.GetUninstallScanContext(inventory, task, true, _ => throw new AssertFailedException());
            CollectionAssert.AreEqual(inventory, simulated.ToArray());
        }
        finally
        {
            release.Set();
            worker.Join(TimeSpan.FromSeconds(5));
        }
    }
}
