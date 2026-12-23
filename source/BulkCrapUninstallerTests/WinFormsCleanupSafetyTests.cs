using System;
using System.Collections.Generic;
using System.IO;
using BulkCrapUninstaller.Functions;
using BulkCrapUninstaller.Functions.ApplicationList;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Junk.Containers;
using UninstallTools.Uninstaller;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class WinFormsCleanupSafetyTests
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("bcu-review-");
    private readonly ApplicationUninstallerEntry _app = new() { DisplayName = "Example" };

    [TestCleanup]
    public void Cleanup() => _folder.Delete(true);

    private static ApplicationDiscoveryOptions Options(string helper = "", bool registry = true) => new()
    {
        ScanRegistry = registry,
        ScanSteam = helper == "SteamHelper.exe",
        ScanOculus = helper == "OculusHelper.exe",
        ScanStoreApps = helper == "StoreAppHelper.exe",
        ScanPreDefined = helper == "ScriptHelper.exe",
        ScanWinUpdates = helper == "WinUpdateHelper.exe"
    };

    [TestMethod]
    [DataRow("SteamHelper.exe")]
    [DataRow("OculusHelper.exe")]
    [DataRow("StoreAppHelper.exe")]
    [DataRow("ScriptHelper.exe")]
    [DataRow("WinUpdateHelper.exe")]
    public void OnlyEnabledHelpersAreRequired(string helper)
    {
        InventorySnapshot Discover(string enabled) =>
            InventorySnapshot.Discover(Options(enabled), _folder.FullName, _ => [_app]);

        Assert.IsTrue(Discover("").CanClean);
        var missing = Discover(helper);
        Assert.IsFalse(missing.CanClean);
        Assert.HasCount(1, missing.Warnings);
        Assert.AreEqual(helper, ((FileNotFoundException)missing.Warnings[0]).FileName);
        File.WriteAllText(Path.Combine(_folder.FullName, helper), string.Empty);
        Assert.IsTrue(Discover(helper).CanClean);
    }

    [TestMethod]
    public void EmptyOrIncompleteInventoriesNeverStartReview()
    {
        var disabled = InventorySnapshot.Discover(Options(registry: false), _folder.FullName, _ => [_app]);
        var partial = InventorySnapshot.Discover(Options(), _folder.FullName, warn => WithWarning(_app, warn));
        Assert.AreSame(_app, partial.Entries[0]);
        Assert.HasCount(1, partial.Warnings);
        foreach (var source in new[] { InventorySnapshot.Empty, new InventorySnapshot([], true), disabled, partial })
        {
            Assert.IsFalse(source.CanClean);
            Assert.Throws<InvalidOperationException>(() => new CleanupReview(source, _ => throw new AssertFailedException()));
        }
    }

    [TestMethod]
    public void LateScanWarningPreservesCandidatesButBlocksRemoval()
    {
        var source = new InventorySnapshot([_app], true);
        var item = new Candidate();
        var review = new CleanupReview(source, warn => WithWarning(item, warn));
        Assert.AreSame(item, review.Candidates[0]);
        Assert.HasCount(1, review.Warnings);
        Assert.IsFalse(review.CanDelete(source));
        Assert.IsFalse(review.TryBeginRemoval(source, [item], () => Assert.Fail()));
    }

    private static IEnumerable<T> WithWarning<T>(T item, Action<Exception> warn)
    {
        yield return item;
        warn(new IOException("Synthetic read failure"));
    }

    [TestMethod]
    public void CancellationAndFailurePropagateWithoutPublishingResults()
    {
        var source = new InventorySnapshot([_app], true);
        void Verify<T>(T error) where T : Exception
        {
            Assert.AreSame(error, Assert.Throws<T>(() =>
                InventorySnapshot.Discover(Options(), _folder.FullName, _ => throw error)));
            Assert.AreSame(error, Assert.Throws<T>(() => new CleanupReview(source, _ => throw error)));
        }
        Verify(new OperationCanceledException());
        Verify(new IOException());
    }

    [TestMethod]
    public void OnlyCurrentDistinctCandidatesCanBeUsedOnceEvenWhenRemovalFails()
    {
        var source = new InventorySnapshot([_app], true);
        var first = new Candidate();
        var second = new Candidate();
        var review = new CleanupReview(source, _ => [first, second]);
        var invalidations = 0;
        bool Begin(InventorySnapshot current, params IJunkResult[] items) =>
            review.TryBeginRemoval(current, items, () => invalidations++);

        Assert.IsFalse(Begin(new InventorySnapshot(source.Entries, true), first));
        Assert.IsFalse(Begin(source));
        Assert.IsFalse(Begin(source, first, first));
        Assert.IsFalse(Begin(source, first, new Candidate()));
        Assert.AreEqual(0, invalidations);
        Assert.IsTrue(Begin(source, second, first));
        Assert.AreEqual(1, invalidations);
        Assert.Throws<IOException>(second.Delete);
        Assert.IsFalse(review.CanDelete(source));
        Assert.IsFalse(Begin(source, first));
        Assert.AreEqual(1, invalidations);
    }

    [TestMethod]
    public void AbortedFailedOrSupersededRefreshDiscardsEvenFullyMaterializedResults()
    {
        var ready = new InventorySnapshot([_app], true);
        var partial = new InventorySnapshot([_app], false);
        Assert.AreSame(ready, InventorySnapshot.ForPublication(ready, null, false));
        Assert.AreSame(partial, InventorySnapshot.ForPublication(partial, null, false));
        Assert.AreSame(InventorySnapshot.Empty, InventorySnapshot.ForPublication(null, null, false));
        Assert.AreSame(InventorySnapshot.Empty, InventorySnapshot.ForPublication(ready, null, true));
        Assert.AreSame(InventorySnapshot.Empty, InventorySnapshot.ForPublication(ready, new IOException(), false));
        Assert.AreSame(InventorySnapshot.Empty, InventorySnapshot.ForPublication(ready, new OperationCanceledException(), false));
    }

    [TestMethod]
    public void ManualReviewPausesOtherJobsAndOnlyFinishesTheProcessedSelection()
    {
        var first = new BulkUninstallEntry(_app, false, UninstallStatus.Waiting);
        var second = new BulkUninstallEntry(new ApplicationUninstallerEntry(), false, UninstallStatus.Waiting);
        var paused = new BulkUninstallEntry(new ApplicationUninstallerEntry(), false, UninstallStatus.Paused);
        var queue = new[] { first, second, paused };
        Assert.IsTrue(CleanupReview.WithQueuePaused(queue, () =>
        {
            Assert.AreEqual(UninstallStatus.Paused, first.CurrentStatus);
            Assert.AreEqual(UninstallStatus.Paused, second.CurrentStatus);
            first.ForceFinished();
        }));
        Assert.AreEqual(UninstallStatus.Completed, first.CurrentStatus);
        Assert.AreEqual(UninstallStatus.Waiting, second.CurrentStatus);
        Assert.AreEqual(UninstallStatus.Paused, paused.CurrentStatus);
        Assert.Throws<OperationCanceledException>(() =>
            CleanupReview.WithQueuePaused(queue, () => throw new OperationCanceledException()));
        Assert.AreEqual(UninstallStatus.Waiting, second.CurrentStatus);
        Assert.AreEqual(UninstallStatus.Paused, paused.CurrentStatus);
    }

    [TestMethod]
    public void OnlyUniqueManualTargetsAreReboundAndSharedDirectoriesStayProtected()
    {
        ApplicationUninstallerEntry App(string key) => new()
        {
            DisplayName = "Example", RegistryPath = key, InstallLocation = @"C:\Shared"
        };
        var selected = App("First");
        var refreshed = App("First");
        var other = App("Other");
        Assert.AreSame(refreshed, new InventorySnapshot([other, refreshed], true).ResolveManualTarget(selected));
        Assert.AreSame(selected, new InventorySnapshot([other], true).ResolveManualTarget(selected));
        Assert.AreSame(selected, new InventorySnapshot([refreshed, App("First")], true).ResolveManualTarget(selected));
        var game = new ApplicationUninstallerEntry { RatingId = "Steam App 123", UninstallString = "example" };
        var updated = new ApplicationUninstallerEntry { RatingId = "Steam App 123", UninstallString = "example" };
        Assert.AreSame(updated, new InventorySnapshot([updated], true).ResolveManualTarget(game));
    }

    [TestMethod]
    public void ChangedSourcesAndFoldersRequireNewDiscovery()
    {
        var options = new ApplicationDiscoveryOptions { CustomProgramFiles = [@"C:\Example"] };
        var snapshot = InventorySnapshot.Discover(options, _folder.FullName, _ => [_app]);
        Assert.IsTrue(snapshot.Matches(new ApplicationDiscoveryOptions { CustomProgramFiles = [@"c:\example"] }));
        Assert.IsFalse(snapshot.Matches(new ApplicationDiscoveryOptions { CustomProgramFiles = [@"C:\Other"] }));
        Assert.IsFalse(snapshot.Matches(new ApplicationDiscoveryOptions { ScanSteam = false, CustomProgramFiles = [@"C:\Example"] }));
        Assert.IsFalse(InventorySnapshot.Empty.Matches(options));
    }

    [TestMethod]
    public void PrecomputedItemCannotBeReplayedInAnotherReviewOfTheSameBatch()
    {
        var attempted = new BatchCleanupHistory();
        var old = new Candidate();
        var folder = new FileSystemJunk(_folder, _app, null);
        var source = new InventorySnapshot([_app], true);
        var first = new CleanupReview(source, _ => [old, folder], attempted);
        Assert.IsTrue(first.TryBeginRemoval(source, [old, folder], () => { }));
        var fresh = new Candidate();
        var next = new InventorySnapshot([_app], true);
        var review = new CleanupReview(next, _ => [old, fresh, new FileSystemJunk(_folder, _app, null)], attempted);
        Assert.HasCount(1, review.Candidates);
        Assert.AreSame(fresh, review.Candidates[0]);
        Assert.IsFalse(review.TryBeginRemoval(next, [old], () => Assert.Fail()));
    }

    [TestMethod]
    public void OnlySuccessfulKnownTargetsAreCountedOnceEvenAfterPartialFailure()
    {
        var other = new ApplicationUninstallerEntry { DisplayName = "Other" };
        var outcome = new CleanupOutcome([_app, other]);
        outcome.Process(new Candidate(_app));
        outcome.Process(new Candidate(_app));
        outcome.Process(new Candidate(new ApplicationUninstallerEntry()));
        outcome.Process(new FakeCommand(other));
        Assert.Throws<IOException>(() => outcome.Process(new Candidate(other, true)));
        Assert.HasCount(1, outcome.ProcessedApplications);
        CollectionAssert.Contains(new List<ApplicationUninstallerEntry>(outcome.ProcessedApplications), _app);
    }

    private sealed class FakeCommand(ApplicationUninstallerEntry app) : RunProcessJunk(app, null, null, "Test")
    {
        public override void Delete() { }
    }

    // Distinct candidates may compare equal. Only the exact objects reviewed are eligible.
    private sealed class Candidate : JunkResultBase
    {
        private readonly bool _fail;
        public Candidate() : this(null, true) { }
        public Candidate(ApplicationUninstallerEntry app, bool fail = false) : base(app, null) => _fail = fail;
        public override bool Equals(object obj) => obj is Candidate;
        public override int GetHashCode() => 0;
        public override string GetDisplayName() => "Example";
        public override void Backup(string backupDirectory) => Assert.Fail();
        public override void Open() => Assert.Fail();
        public override void Delete()
        {
            if (_fail) throw new IOException("Synthetic removal failure");
        }
    }
}
