using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ModelList;
using UninstallTools.Junk.Finders.Registry;
using System.Globalization;
using System.Windows.Forms;
using BulkCrapUninstaller.Forms;
using BulkCrapUninstaller.Functions;
using BulkCrapUninstaller.Functions.ApplicationList;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Junk;
using UninstallTools.Junk.Confidence;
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
        ScanStoreApps = helper == "StoreAppHelper.exe"
    };

    [TestMethod]
    [DataRow("SteamHelper.exe")]
    [DataRow("OculusHelper.exe")]
    [DataRow("StoreAppHelper.exe")]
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
    public void DefaultInventoryCanBeReviewedWithOnlyTheThreeApplicationHelpers()
    {
        foreach (var helper in new[] { "SteamHelper.exe", "OculusHelper.exe", "StoreAppHelper.exe" })
            File.WriteAllText(Path.Combine(_folder.FullName, helper), string.Empty);

        var snapshot = InventorySnapshot.Discover(new ApplicationDiscoveryOptions(), _folder.FullName, _ => [_app]);
        Assert.IsEmpty(snapshot.Warnings);
        Assert.IsTrue(snapshot.CanClean);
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
        var item = new Candidate(NewFile(), null, true);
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
        var first = new Candidate(NewFile(), null, true);
        var second = new Candidate(NewFile(), null, true);
        var review = new CleanupReview(source, _ => [first, second]);
        var invalidations = 0;
        bool Begin(InventorySnapshot current, params IJunkResult[] items) =>
            review.TryBeginRemoval(current, items, () => invalidations++);

        Assert.IsFalse(Begin(new InventorySnapshot(source.Entries, true), first));
        Assert.IsFalse(Begin(source));
        Assert.IsFalse(Begin(source, first, first));
        Assert.IsFalse(Begin(source, first, new Candidate(NewFile(), null, true)));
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
        using var task = UninstallManager.CreateBulkUninstallTask([first, second, paused],
            new BulkUninstallConfiguration(false, true, false));
        Assert.IsTrue(task.WithQueuePaused(() =>
        {
            Assert.AreEqual(UninstallStatus.Paused, first.CurrentStatus);
            Assert.AreEqual(UninstallStatus.Paused, second.CurrentStatus);
            first.ForceFinished();
        }));
        Assert.AreEqual(UninstallStatus.Completed, first.CurrentStatus);
        Assert.AreEqual(UninstallStatus.Waiting, second.CurrentStatus);
        Assert.AreEqual(UninstallStatus.Paused, paused.CurrentStatus);
        Assert.Throws<OperationCanceledException>(() =>
            task.WithQueuePaused(() => throw new OperationCanceledException()));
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
        var old = new Candidate(NewFile(), null, true);
        var folder = new FakeFolder(_folder.CreateSubdirectory("target"), _app);
        var source = new InventorySnapshot([_app], true);
        var first = new CleanupReview(source, _ => [old, folder], attempted);
        Assert.IsTrue(first.TryBeginRemoval(source, [old, folder], () => { }));
        Assert.Throws<IOException>(() => first.Process(old));
        first.Process(folder);
        Assert.Throws<InvalidOperationException>(() => first.Process(old));
        var fresh = new Candidate(NewFile(), null, true);
        var next = new InventorySnapshot([_app], true);
        var review = new CleanupReview(next, _ => [old, fresh, new FakeFolder(_folder.CreateSubdirectory("target"), _app)], attempted);
        Assert.HasCount(1, review.Candidates);
        Assert.AreSame(fresh, review.Candidates[0]);
        Assert.IsFalse(review.TryBeginRemoval(next, [old], () => Assert.Fail()));
    }

    [TestMethod]
    public void OnlySuccessfulKnownTargetsAreCountedOnceEvenAfterPartialFailure()
    {
        var other = new ApplicationUninstallerEntry { DisplayName = "Other" };
        var first = new Candidate(NewFile(), _app);
        var second = new Candidate(NewFile(), _app);
        var outside = new Candidate(NewFile(), new ApplicationUninstallerEntry());
        var file = new Candidate(NewFile(), other);
        var failure = new Candidate(NewFile(), other, true);
        var source = new InventorySnapshot([_app, other], true);
        var review = new CleanupReview(source, _ => [first, second, outside, file, failure]);
        Assert.IsTrue(review.TryBeginRemoval(source, review.Candidates, () => { }));
        review.Process(first);
        review.Process(outside);
        review.Process(file);
        Assert.IsEmpty(review.CompletedApplications(source.Entries));
        review.Process(second);
        Assert.Throws<IOException>(() => review.Process(failure));
        var completed = new List<ApplicationUninstallerEntry>(review.CompletedApplications(source.Entries));
        Assert.HasCount(1, completed);
        Assert.AreSame(_app, completed[0]);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void PartialFailureNeverCompletesTheSameApplication(bool failFirst)
    {
        var source = new InventorySnapshot([_app], true);
        var success = new Candidate(NewFile(), _app);
        var failure = new Candidate(NewFile(), _app, true);
        var review = new CleanupReview(source, _ => [success, failure]);
        Assert.IsTrue(review.TryBeginRemoval(source, review.Candidates, () => { }));
        if (failFirst) Assert.Throws<IOException>(() => review.Process(failure));
        review.Process(success);
        if (!failFirst) Assert.Throws<IOException>(() => review.Process(failure));
        Assert.IsEmpty(review.CompletedApplications(source.Entries));
    }

    [TestMethod]
    public void CancellationAllowsOnlyUnstartedItemsInAFreshReview()
    {
        var history = new BatchCleanupHistory();
        var source = new InventorySnapshot([_app], true);
        var success = new Candidate(NewFile(), _app);
        var cancelled = new CancelledItem(NewFile(), _app);
        var unstarted = new FakeFolder(_folder.CreateSubdirectory("target"), _app);
        var review = new CleanupReview(source, _ => [success, cancelled, unstarted], history);
        Assert.IsTrue(review.TryBeginRemoval(source, review.Candidates, () => { }));
        review.Process(success);
        Assert.Throws<OperationCanceledException>(() => review.Process(cancelled));
        Assert.IsEmpty(review.CompletedApplications(source.Entries));
        Assert.IsFalse(review.CanDelete(source));
        var next = new InventorySnapshot([_app], true);
        var refreshed = new FakeFolder(_folder.CreateSubdirectory("target"), _app);
        var retry = new CleanupReview(next, _ => [success, cancelled, refreshed], history);
        Assert.HasCount(1, retry.Candidates);
        Assert.AreSame(refreshed, retry.Candidates[0]);
        Assert.IsTrue(retry.TryBeginRemoval(next, [refreshed], () => { }));
        retry.Process(refreshed);
        Assert.HasCount(1, retry.CompletedApplications(next.Entries));
    }

    [TestMethod]
    public void RemovingAnUnrelatedFileNeverCompletesAManualUninstall()
    {
        var source = new InventorySnapshot([_app], true);
        var history = new BatchCleanupHistory();
        var file = new Candidate(NewFile(), _app);
        var review = new CleanupReview(source, _ => [file], history);
        Assert.IsTrue(review.TryBeginRemoval(source, [file], () => { }));
        Assert.IsFalse(history.Contains(file));
        Assert.IsEmpty(review.CompletedApplications(source.Entries));
        review.Process(file);
        Assert.IsTrue(history.Contains(file));
        Assert.IsEmpty(review.VerifiedManualRemovals(source.Entries));
    }

    [TestMethod]
    public void LowConfidenceOnlyResultsRemainAvailableForReadOnlyReview()
    {
        var source = new InventorySnapshot([_app], true);
        var low = new Candidate(NewFile(), _app);
        low.Confidence.Add(-1);
        var clean = new CleanupReview(source, _ => [low]);
        Assert.IsFalse(clean.ShouldPreview(false));
        Assert.IsTrue(clean.ShouldPreview(true));
        var partial = new CleanupReview(source, warn => WithWarning(low, warn));
        Assert.IsTrue(partial.ShouldPreview(false));
        Assert.IsFalse(partial.CanDelete(source));
        Assert.IsFalse(new CleanupReview(source, _ => []).ShouldPreview(true));
    }

    [TestMethod]
    public void LostDirectoryDuringDiscoveryKeepsInventoryReadOnly()
    {
        var missing = new DirectoryInfo(Path.Combine(_folder.FullName, "removed-during-discovery"));
        var snapshot = InventorySnapshot.Discover(Options(), _folder.FullName, report =>
        {
            Assert.IsEmpty(DirectoryFactory.ScanDirectory(missing, [], report));
            return [_app];
        });
        Assert.IsFalse(snapshot.CanClean);
        Assert.HasCount(1, snapshot.Entries);
        Assert.HasCount(1, snapshot.Warnings);
        Assert.IsInstanceOfType<DirectoryNotFoundException>(snapshot.Warnings[0]);
    }

    [TestMethod]
    public void InstallLocationPreservesNetworkSharesAndDriveRoots()
    {
        _app.InstallLocation = @"\\server\share\Vendor\Game\";
        Assert.AreEqual(@"\\server\share\Vendor\Game", _app.InstallLocation);
        _app.InstallLocation = @"C:\";
        Assert.AreEqual(@"C:\", _app.InstallLocation);
    }

    [TestMethod]
    public void AnAttemptedFailureCannotBeHiddenByAnotherSuccessfulItem()
    {
        var source = new InventorySnapshot([_app], true);
        var success = new Candidate(NewFile(), _app);
        var failure = new Candidate(NewFile(), _app, true);
        var review = new CleanupReview(source, _ => [success, failure]);
        Assert.IsTrue(review.TryBeginRemoval(source, review.Candidates, () => { }));
        Assert.Throws<IOException>(() => review.Process(failure));
        review.Process(success);
        Assert.IsEmpty(review.CompletedApplications(source.Entries));
    }

    [STATestMethod]
    public void ReviewListsEveryScoreAndSelectsGoodMatchesWithoutDirectEvidence()
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("zh-Hant");
            var app = new ApplicationUninstallerEntry { DisplayName = "Audio Studio" };
            var direct = new RegistryKeyJunk(@"HKEY_CURRENT_USER\Software\Audio Studio", app,
                new UninstallTools.Junk.Finders.TargetedReferences());
            var registration = new RegistryValueJunk(@"HKEY_CURRENT_USER\Software\RegisteredApplications",
                "Audio Studio", app, new UninstallTools.Junk.Finders.TargetedReferences());
            registration.Confidence.Add(ConfidenceRecords.ExplicitConnection);
            direct.Confidence.Add(ConfidenceRecords.ExplicitConnection);
            var folder = new FileSystemJunk(new DirectoryInfo(@"C:\Example\Audio Studio"), app,
                new UninstallTools.Junk.Finders.Drive.InstallLocationScanner([]));
            folder.Confidence.Add(ConfidenceRecords.ExplicitConnection);
            var link = new FileSystemJunk(new FileInfo(@"C:\Users\Public\Desktop\Audio Studio.lnk"), app,
                new UninstallTools.Junk.Finders.Misc.ShortcutTarget(@"C:\Users\Public\Desktop\Audio Studio.lnk",
                    @"C:\Example\Audio Studio\Audio Studio.exe"));
            link.Confidence.Add(ConfidenceRecords.ExplicitConnection);
            var other = new RegistryKeyJunk(@"HKEY_CURRENT_USER\Software\Studio", app, null);
            other.Confidence.Add(ConfidenceRecords.ProductNamePerfectMatch);
            other.Confidence.Add(ConfidenceRecords.CompanyNameMatch);
            var weak = new RegistryKeyJunk(@"HKEY_CURRENT_USER\Software\Audio Studio Legacy", app, null);
            weak.Confidence.Add(ConfidenceRecords.ProductNameDodgyMatch);
            var unknown = new RegistryKeyJunk(@"HKEY_CURRENT_USER\Software\Audio Studio Player", app, null);
            using var window = new JunkRemoveWindow([folder, link, direct, registration, other, weak, unknown], true,
                targeted: true, automaticRegistryBackup: true, showLowConfidence: false);
            window.Show();
            Application.DoEvents();
            CollectionAssert.AreEquivalent(new IJunkResult[] { folder, link, direct, registration, other }, new List<IJunkResult>(window.SelectedJunk));
            Assert.AreSame(window.CancelButton, window.AcceptButton);
            Assert.IsFalse(window.Controls.Find("comboBoxChecker", true)[0].Visible);
            Assert.IsFalse(window.Controls.Find("checkBoxHideLowConfidence", true)[0].Visible);
            var list = (ListView)window.Controls.Find("objectListViewMain", true)[0];
            Assert.AreEqual(7, list.Items.Count);
            Assert.IsTrue(list.Height >= window.LogicalToDeviceUnits(160));
            Assert.AreEqual("建議與分數", list.Columns[1].Text);
            Assert.IsTrue(window.Controls.Find("buttonAccept", true)[0].Height >= window.LogicalToDeviceUnits(40));
            WindowImage.Capture(window, "Leftovers-zh-Hant.png");
        }
        finally { CultureInfo.CurrentUICulture = original; }
    }

    [STATestMethod]
    public void DataAndRegistrySuggestionsAreVisibleButRequireAnExplicitCheck()
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("zh-Hant");
            var app = new ApplicationUninstallerEntry { DisplayName = "Audio Studio Pro" };
            var direct = new RegistryKeyJunk(@"HKEY_CURRENT_USER\Software\Northwind\Audio Studio Pro", app,
                new UninstallTools.Junk.Finders.TargetedReferences());
            direct.Confidence.Add(ConfidenceRecords.ExplicitConnection);
            var hint = new RegistryKeyJunk(@"HKEY_CURRENT_USER\Software\Northwind\Audio Studio", app,
                new RegistryNameHints([app]));
            hint.Confidence.Add(0);

            var data = new FileSystemJunk(_folder, app,
                new UninstallTools.Junk.Finders.Drive.ApplicationDataHints([app], []));
            data.Confidence.Add(new ConfidenceRecord(0) { Ambiguous = true });
            using var window = new JunkRemoveWindow([direct, hint, data], true, targeted: true);
            window.Show();
            Application.DoEvents();
            var list = (ModelListView<IJunkResult>)window.Controls.Find("objectListViewMain", true).Single();
            Assert.HasCount(3, list.FilteredObjects);
            Assert.AreSame(direct, window.SelectedJunk.Single());
            Assert.IsFalse(list.CheckOnRowClick);
            Assert.AreEqual(2, list.Items.Cast<ListViewItem>().Count(item => item.SubItems[1].Text.StartsWith("自行決定", StringComparison.Ordinal)));
            Assert.AreSame(window.CancelButton, window.AcceptButton);
            WindowImage.Capture(window, "Registry-review-zh-Hant.png");
            list.SetChecks([hint]);
            Assert.AreSame(hint, window.SelectedJunk.Single());

            using var onlyHint = new JunkRemoveWindow([data], true, targeted: true);
            Assert.IsEmpty(onlyHint.SelectedJunk);
            Assert.IsFalse(onlyHint.Controls.Find("buttonAccept", true).Single().Enabled);
        }
        finally { CultureInfo.CurrentUICulture = original; }
    }

    [TestMethod]
    public void ADeepScanNeverSuppressesAnEntireListOfWeakSuggestions()
    {
        var source = new InventorySnapshot([_app], true);
        var low = new Candidate(NewFile(), _app);
        low.Confidence.Add(-3);
        var review = new CleanupReview(source, _ => [low], afterUninstall: true);
        Assert.IsTrue(review.ShouldPreview(false));
        Assert.IsEmpty(review.AutomaticItems);
        Assert.IsNull(AppUninstaller.DefaultCleanupSelection(review.AutomaticItems, review.Candidates, true, true));
        Assert.IsTrue(review.TryBeginRemoval(source, [low], () => { }));
    }

    [TestMethod]
    public void AnUncheckedChildKeepsItsAncestorsUncheckedAcrossBatchEntries()
    {
        var folder = new FileSystemJunk(_folder, _app, null);
        var file = new Candidate(NewFile(), _app);
        var tree = new RegistryKeyJunk(@"HKCU\Software\Audio Studio", _app, null);
        var child = new RegistryKeyJunk(@"HKCU\Software\Audio Studio\Shell", _app, null);
        var value = new RegistryValueJunk(@"HKCU\Software\Audio Studio\Shell", "Open", _app, null);
        var other = new RegistryKeyJunk(@"HKCU\Software\Audio Studio Plus", _app, null);
        foreach (var item in new IJunkResult[] { folder, tree, child, other })
            item.Confidence.Add(ConfidenceRecords.ProductNamePerfectMatch);
        IJunkResult[] all = [folder, file, tree, child, value, other];
        var recommended = CleanupSelection.Recommended(all).ToList();
        Assert.AreSame(other, recommended.Single());
        Assert.IsFalse(CleanupSelection.HasConflict(all, recommended));
    }

    [STATestMethod]
    public void PreviewCountsOnlyVisibleCheckedItemsAndDisablesEmptySelection()
    {
        var recommended = new RegistryKeyJunk(@"HKEY_CURRENT_USER\Software\Example", _app, null);
        recommended.Confidence.Add(ConfidenceRecords.ExplicitConnection);
        var uncertain = new RegistryValueJunk(@"HKEY_CURRENT_USER\Software\Other", "Name", _app, null);
        uncertain.Confidence.Add(1);
        using var window = new JunkRemoveWindow([recommended, uncertain], true);
        var button = window.Controls.Find("buttonAccept", true)[0];
        Assert.IsTrue(button.Enabled);
        StringAssert.Contains(window.Text, "(1/2)", StringComparison.Ordinal);

        using var empty = new JunkRemoveWindow([uncertain], true);
        Assert.IsFalse(empty.Controls.Find("buttonAccept", true)[0].Enabled);
        StringAssert.Contains(empty.Text, "(0/1)", StringComparison.Ordinal);
    }

    [STATestMethod]
    public void AllLowConfidencePreviewShowsRowsUncheckedAndKeepsIncompleteScanLocked()
    {
        var low = new Candidate(NewFile(), _app);
        low.Confidence.Add(-1);
        using var window = new JunkRemoveWindow([low], false);
        var list = (ListView)window.Controls.Find("objectListViewMain", true)[0];
        Assert.AreEqual(1, list.Items.Count);
        Assert.IsEmpty(new List<IJunkResult>(window.SelectedJunk));
        Assert.IsFalse(window.Controls.Find("buttonAccept", true)[0].Enabled);
    }

    private sealed class FakeFolder(DirectoryInfo folder, ApplicationUninstallerEntry app) : FileSystemJunk(folder, app, null)
    {
        internal override void Delete() { }
    }

    private FileInfo NewFile()
    {
        // A random three-letter extension can accidentally designate a protected document or backup.
        var path = Path.Combine(_folder.FullName, Guid.NewGuid().ToString("N") + ".bin");
        File.WriteAllText(path, "test");
        return new FileInfo(path);
    }

    private sealed class CancelledItem(FileInfo file, ApplicationUninstallerEntry app) : Candidate(file, app)
    {
        internal override void Delete() => throw new OperationCanceledException();
    }

    private class Candidate(FileInfo file, ApplicationUninstallerEntry? app, bool fail = false) : FileSystemJunk(file, app, null)
    {
        public override bool Equals(object? obj) => obj is Candidate;
        public override int GetHashCode() => 0;
        internal override void Delete()
        {
            if (fail) throw new IOException("Synthetic removal failure");
        }
    }
}
