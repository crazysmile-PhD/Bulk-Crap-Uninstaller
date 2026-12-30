using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BulkCrapUninstaller.Functions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Junk;
using UninstallTools.Junk.Containers;
using UninstallTools.Junk.Finders.Drive;
using UninstallTools.Uninstaller;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class ReviewedSelectionTests
{
    private readonly ReinstalledProduct _registration = new();
    // A random .bak or .pdf suffix would protect the entire fixture from cleanup review.
    private readonly DirectoryInfo _root = Directory.CreateDirectory(
        Path.Combine(Path.GetTempPath(), "bcu-checked-" + Guid.NewGuid().ToString("N")));
    private readonly ApplicationUninstallerEntry _app = new() { DisplayName = "Alpha" };
    private const string Key = @"HKEY_LOCAL_MACHINE\Software\Example\Demo";

    [TestCleanup]
    public void Cleanup()
    {
        _registration.Cleanup();
        _root.Delete(true);
    }

    private static CleanupReview Begin(InventorySnapshot snapshot, params IJunkResult[] selected)
    {
        var review = new CleanupReview(snapshot, _ => selected);
        Assert.IsTrue(review.TryBeginRemoval(snapshot, selected, () => { }));
        return review;
    }

    [TestMethod]
    public void UnreviewableInstallationContentsBlockWholeFolderRecycling()
    {
        using var held = new FileStream(Path.Combine(_root.FullName, "locked.exe"), FileMode.CreateNew,
            FileAccess.ReadWrite, FileShare.None);
        var sub = _root;
        for (var i = 0; i < 34; i++) sub = sub.CreateSubdirectory("d");
        var item = RemovedInstallation();
        var snapshot = new InventorySnapshot([new ApplicationUninstallerEntry { DisplayName = "Other" }], true);
        var review = new CleanupReview(snapshot, _ => [item]);
        Assert.IsEmpty(review.Candidates);
        Assert.IsEmpty(review.Warnings);
        Assert.IsFalse(review.TryBeginRemoval(snapshot, [item], () => Assert.Fail()));
        Assert.AreEqual(0, item.Calls);
    }

    [TestMethod]
    [DataRow(@"Local\Session.sublime_session")]
    [DataRow(@"State\UnsavedFiles\1.tmp")]
    [DataRow(@"State\auto-recovery\page.bin")]
    [DataRow(@"Cache\Backups\1.dat")]
    [DataRow(@"Cache\未儲存\page.bin")]
    [DataRow(@"Cache\Word\AutoSave.asd")]
    [DataRow(@"Cache\Notes.bak.1")]
    [DataRow(@"User\presentation.pptx")]
    [DataRow(@"User\Projects\track.dat")]
    public void PersonalDataProtectsManualAndRegisteredParentsWithoutBlockingSafeChildren(string relative)
    {
        var path = Path.Combine(_root.FullName, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "keep");
        var whole = RemovedInstallation();
        var snapshot = new InventorySnapshot([new ApplicationUninstallerEntry { DisplayName = "Other" }], true);
        var manual = new Folder(_root, _app, new ApplicationDataHints([_app], [_root.FullName]));
        var safe = new Folder(_root.CreateSubdirectory("Disposable"), _app);
        var review = new CleanupReview(snapshot, _ => [whole, manual, safe], afterUninstall: true);
        Assert.IsEmpty(review.Warnings);
        Assert.AreSame(safe, review.Candidates.Single());
        Assert.IsFalse(review.TryBeginRemoval(snapshot, [whole, safe], () => Assert.Fail()));
        Assert.IsFalse(review.TryBeginRemoval(snapshot, [manual], () => Assert.Fail()));
        Assert.IsTrue(review.TryBeginRemoval(snapshot, [safe], () => { }));
        review.Process(safe);
        Assert.AreEqual(1, safe.Calls);
        Assert.AreEqual("keep", File.ReadAllText(path));
    }

    [TestMethod]
    public void IndividuallyReportedFilesCannotBypassAProtectedAncestor()
    {
        var state = _root.CreateSubdirectory(@"Backups\Cache");
        var file = Path.Combine(state.FullName, "index.bin");
        File.WriteAllText(file, "keep");
        var cell = new FileSystemJunk(new FileInfo(file), _app, null);
        var folder = new Folder(state, _app);
        var snapshot = new InventorySnapshot([_app], true);
        var review = new CleanupReview(snapshot, _ => [cell, folder]);
        Assert.IsEmpty(review.Candidates);
        Assert.IsEmpty(review.Warnings);
        Assert.IsFalse(review.TryBeginRemoval(snapshot, [cell], () => Assert.Fail()));
        Assert.IsFalse(review.TryBeginRemoval(snapshot, [folder], () => Assert.Fail()));
        Assert.AreEqual("keep", File.ReadAllText(file));
    }

    [TestMethod]
    [DataRow(true, "late.wbk")]
    [DataRow(false, "new.bin")]
    public void NewlyAddedFilesBlockRecyclingEvenWhenFolderDatesAreRestored(bool whole, string name)
    {
        var nested = _root.CreateSubdirectory(@"State\Cache");
        var item = whole ? RemovedInstallation() : new Folder(_root, _app);
        var snapshot = new InventorySnapshot([new ApplicationUninstallerEntry { DisplayName = "Other" }], true);
        var review = Begin(snapshot, item);
        var original = Directory.GetLastWriteTimeUtc(nested.FullName);
        var file = Path.Combine(nested.FullName, name);
        File.WriteAllText(file, "keep");
        Directory.SetLastWriteTimeUtc(nested.FullName, original);
        Assert.Throws<IOException>(() => review.Process(item));
        Assert.AreEqual(0, item.Calls);
        Assert.AreEqual("keep", File.ReadAllText(file));
    }

    [TestMethod]
    public void EmptyProgramRootsStillUseTheNormalApplicationScanners()
    {
        _ = RemovedInstallation();
        _app.DisplayName = "BCU-" + Guid.NewGuid().ToString("N");
        var other = new ApplicationUninstallerEntry { DisplayName = "Other" };
        var result = JunkManager.FindJunk([_app], [other], _ => { }, [], error => Assert.Fail(error.Message));
        Assert.AreEqual(_root.FullName, result.Single().GetDisplayName());
    }

    [TestMethod]
    public void AProductReinstalledBeforeReviewCannotFallBackToFileByFileRemoval()
    {
        var item = RemovedInstallation();
        var snapshot = new InventorySnapshot([new ApplicationUninstallerEntry { DisplayName = "Other" }], true);
        _registration.Register();
        var review = new CleanupReview(snapshot, _ => [item]);
        Assert.IsFalse(review.CanDelete(snapshot));
        Assert.IsFalse(review.TryBeginRemoval(snapshot, [item], () => Assert.Fail()));
        Assert.AreEqual(0, item.Calls);
    }

    [TestMethod]
    public void AReinstalledProductProtectsItsRemainingFolder()
    {
        var item = RemovedInstallation();
        var snapshot = new InventorySnapshot([new ApplicationUninstallerEntry { DisplayName = "Other" }], true);
        var review = Begin(snapshot, item);
        _registration.Register();
        Assert.Throws<IOException>(() => review.Process(item));
        Assert.AreEqual(0, item.Calls);
    }

    private Folder RemovedInstallation()
    {
        _app.IsRegistered = true;
        _app.InstallLocation = _root.FullName;
        _app.RegistryPath = _registration.FullName;
        return new Folder(_root, _app, new InstallLocationScanner([]));
    }

    [TestMethod]
    public void AnUncheckedOrHiddenChildPreventsParentDeletion()
    {
        var child = new Folder(_root.CreateSubdirectory("Hidden"), _app);
        child.Confidence.Add(-5);
        var parent = new Folder(new DirectoryInfo(_root.FullName + "\\"), _app);
        var snapshot = new InventorySnapshot([_app], true);
        var review = new CleanupReview(snapshot, _ => [parent, child]);
        Assert.IsTrue(CleanupSelection.HasConflict(review.Candidates, [parent]));
        var conflict = CleanupSelection.FindConflict(review.Candidates, [parent]);
        Assert.AreSame(parent, conflict?.Parent);
        Assert.AreSame(child, conflict?.Unchecked);
        Assert.IsFalse(review.TryBeginRemoval(snapshot, [parent], () => Assert.Fail()));
        Assert.IsTrue(review.TryBeginRemoval(snapshot, [child], () => { }));
        Assert.AreSame(child, review.Actions.Single());
    }

    [TestMethod]
    public void SharedPathsAndSelectedDescendantsAreProcessedExactlyOnce()
    {
        var second = new ApplicationUninstallerEntry { DisplayName = "Beta" };
        var snapshot = new InventorySnapshot([_app, second], true);
        var child = new Folder(_root.CreateSubdirectory("Child"), second);
        var parent = new Folder(_root, _app);
        var duplicate = new Folder(_root, second);
        var review = Begin(snapshot, child, parent, duplicate);
        Assert.Throws<InvalidOperationException>(() => review.Process(child));
        review.Process(review.Actions.Single());
        Assert.AreEqual(1, parent.Calls + duplicate.Calls);
        Assert.AreEqual(0, child.Calls);
        Assert.HasCount(2, review.CompletedApplications(snapshot.Entries));
        Assert.IsEmpty(review.VerifiedManualRemovals(snapshot.Entries));
    }

    [TestMethod]
    public void AChangedDescendantBlocksItsParentBeforeAnyDelete()
    {
        var sub = _root.CreateSubdirectory("Child");
        var child = new Folder(sub, _app);
        var parent = new Folder(_root, _app);
        var snapshot = new InventorySnapshot([_app], true);
        var review = Begin(snapshot, child, parent);
        sub.MoveTo(Path.Combine(_root.FullName, "Renamed"));
        Assert.Throws<IOException>(() => review.Process(parent));
        Assert.AreEqual(0, parent.Calls);
        Assert.IsEmpty(review.CompletedApplications(snapshot.Entries));
    }

    [TestMethod]
    public void RegistryParentCoversOnlyItsOwnSubkeysAndValues()
    {
        var parent = new RegistryKeyJunk(Key, _app, null);
        var value = new RegistryValueJunk(Key, "Show", _app, null);
        var hidden = new RegistryKeyJunk(Key + @"\Child", _app, null);
        var sibling = new RegistryKeyJunk(Key + "Plus", _app, null);
        IJunkResult[] candidates = [parent, value, hidden, sibling];
        Assert.IsTrue(CleanupSelection.HasConflict(candidates, [parent, value]));
        Assert.IsTrue(CleanupSelection.HasConflict(candidates, [parent, hidden]));
        Assert.IsFalse(CleanupSelection.HasConflict(candidates, [parent, hidden, value]));
        Assert.IsFalse(CleanupSelection.HasConflict(candidates, [value]));
        var review = Begin(new InventorySnapshot([_app], true), candidates);
        Assert.HasCount(2, review.Actions);
    }

    [TestMethod]
    public void AReusedRegistrationIsNeitherReboundNorOfferedForRemoval()
    {
        _app.RegistryPath = Key;
        var replacement = new ApplicationUninstallerEntry { DisplayName = "Beta", RegistryPath = Key };
        var snapshot = new InventorySnapshot([replacement], true);
        Assert.AreSame(_app, snapshot.ResolveManualTarget(_app));
        var scanner = new CandidateScanner();
        scanner.Items.Add(new RegistryKeyJunk(Key, _app, null));
        scanner.Items.Add(new RegistryKeyJunk(Key + @"\Child", _app, null));
        scanner.Items.Add(new RegistryKeyJunk(@"HKEY_LOCAL_MACHINE\Software\Example", _app, null));
        scanner.Items.Add(new RegistryKeyJunk(Key + "Plus", _app, null));
        var result = JunkManager.ScanWith([_app], [replacement], _ => { }, [scanner],
            ex => Assert.Fail(ex.Message)).Single();
        Assert.AreEqual(Key + "Plus", result.GetDisplayName());
    }

    [TestMethod]
    public void ARemovedCacheOrStillPresentInstallFolderDoesNotCompleteAnUninstall()
    {
        _app.InstallLocation = _root.FullName;
        var snapshot = new InventorySnapshot([_app], true);
        var folder = new Folder(_root, _app);
        var review = Begin(snapshot, folder);
        review.Process(folder);
        Assert.IsEmpty(review.VerifiedManualRemovals(snapshot.Entries));
        var cache = new Folder(_root.CreateSubdirectory("Cache"), _app);
        var cacheReview = Begin(snapshot, cache);
        cacheReview.Process(cache);
        Assert.IsEmpty(cacheReview.VerifiedManualRemovals(snapshot.Entries));
    }

    [TestMethod]
    public void VerifiedRemovalRequiresAnActualInstallMarkerAndExcludesVendorHandoffs()
    {
        var folder = _root.CreateSubdirectory("Example");
        _app.InstallLocation = folder.FullName;
        var snapshot = new InventorySnapshot([_app], true);
        var item = new Folder(folder, _app);
        var review = Begin(snapshot, item);
        review.Process(item);
        folder.MoveTo(Path.Combine(_root.FullName, "Moved"));
        Assert.AreSame(_app, review.VerifiedManualRemovals(snapshot.Entries).Single());
        _app.UninstallerKind = UninstallerType.Steam;
        Assert.IsEmpty(review.VerifiedManualRemovals(snapshot.Entries));
    }

    [TestMethod]
    public void UnrecognizedRemovalActionsAreBlockedBeforeReview()
    {
        var snapshot = new InventorySnapshot([_app], true);
        var item = new UnrecognizedItem(_app);
        var review = new CleanupReview(snapshot, _ => [item]);
        Assert.HasCount(1, review.Warnings);
        Assert.IsFalse(review.TryBeginRemoval(snapshot, [item], () => Assert.Fail()));
    }

    [TestMethod]
    public void SkipsWithoutAnIdentifiedMissingRegistrationNeverTriggerCleanup()
    {
        foreach (var status in new[] { UninstallStatus.Invalid, UninstallStatus.Skipped, UninstallStatus.Unconfirmed })
            Assert.IsFalse(JunkManager.CanReviewCompleted(new BulkUninstallEntry(_app, false, status)));
    }

    [TestMethod]
    public void ConsoleExitStatusNeverReportsFailureOrCancellationAsSuccess()
    {
        int Code(params UninstallStatus[] statuses) =>
            Bcu.CommandLine.Program.UninstallResult(statuses.Select(status => new BulkUninstallEntry(_app, false, status)));
        Assert.AreEqual(0, Code(UninstallStatus.Completed));
        Assert.AreEqual(1223, Code(UninstallStatus.Completed, UninstallStatus.Skipped));
        Assert.AreEqual(14, Code(UninstallStatus.Unconfirmed));
        Assert.AreEqual(13, Code(UninstallStatus.Failed, UninstallStatus.Unconfirmed));
        Assert.AreEqual(13, Code(UninstallStatus.Protected));
        Assert.AreEqual(13, Code(UninstallStatus.Invalid));
    }

    [TestMethod]
    public void AHelperDisappearingDuringTheScanCannotLeaveACompleteSnapshot()
    {
        var options = new ApplicationDiscoveryOptions();
        var helpers = ApplicationUninstallerFactory.GetRequiredHelperFileNames(options).ToArray();
        foreach (var name in helpers) File.WriteAllText(Path.Combine(_root.FullName, name), "");
        var result = InventorySnapshot.Discover(options, _root.FullName, _ =>
        {
            File.Delete(Path.Combine(_root.FullName, helpers.First()));
            return [_app];
        });
        Assert.IsFalse(result.CanClean);
        Assert.HasCount(1, result.Warnings);
        Assert.HasCount(1, result.Entries);
    }

    [TestMethod]
    public void ProcessModuleMatchingRespectsBoundariesAndSharedRoots()
    {
        var paths = new ProcessPathFilter([@"C:\", @"C:\Tools\.", @"C:\Tools\Editor\", @"C:\Data\app.exe", "relative"],
            [@"c:\tools"]);
        Assert.IsTrue(paths.Matches(@"c:\TOOLS\editor\bin\launch.exe"));
        Assert.IsTrue(paths.Matches(@"C:\Data\app.exe"));
        Assert.IsFalse(paths.Matches(@"C:\Tools\EditorPlus\launch.exe"));
        Assert.IsFalse(paths.Matches(@"C:\Tools\Editor\..\Other\run.exe"));
        Assert.IsFalse(paths.Matches(@"C:\Data\app.exe.bak"));
        Assert.IsFalse(paths.Matches(@"C:\Windows\example.exe"));
        var share = new ProcessPathFilter([@"\\server\share", @"\\server\share\Product"], []);
        Assert.IsTrue(share.Matches(@"\\server\share\Product\bin\run.exe"));
        Assert.IsFalse(share.Matches(@"\\server\share\Another\run.exe"));
        Assert.IsTrue(new ProcessPathFilter([@"C:\", "relative", null], []).IsEmpty);
    }

    [TestMethod]
    public void ProcessDiscoveryDoesNotClaimNeighborsOrTheWholeDrive()
    {
        Assert.IsTrue(BulkUninstallEntry.IsInstalledExecutable(@"C:\Game", @"C:\Game\bin\run.exe"));
        Assert.IsFalse(BulkUninstallEntry.IsInstalledExecutable(@"C:\Game", @"C:\GameTwo\run.exe"));
        Assert.IsFalse(BulkUninstallEntry.IsInstalledExecutable(@"C:\", @"C:\Other\run.exe"));
    }

    private sealed class Folder(DirectoryInfo folder, ApplicationUninstallerEntry app, IJunkSource? source = null)
        : FileSystemJunk(folder, app, source)
    {
        public int Calls { get; private set; }
        internal override void Delete() => Calls++;
    }

    private sealed class UnrecognizedItem(ApplicationUninstallerEntry app) : JunkResultBase(app, null)
    {
        public override string GetDisplayName() => "Unknown";
        public override void Backup(string backupDirectory) => Assert.Fail();
        public override void Open() => Assert.Fail();
        internal override void Delete() => Assert.Fail();
    }
}
