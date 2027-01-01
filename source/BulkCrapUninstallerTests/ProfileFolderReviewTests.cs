#nullable enable
using System;
using System.IO;
using System.Linq;
using Klocman;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Junk;
using UninstallTools.Junk.Containers;
using UninstallTools.Junk.Finders.Drive;

namespace BulkCrapUninstallerTests;

[TestClass]
[TestCategory("RefactorRegression")]
public sealed class ProfileFolderReviewTests
{
    private readonly DirectoryInfo _root = CleanupFixture.Create("bcu-folder-");
    private readonly ApplicationUninstallerEntry _app = new()
    {
        DisplayName = "FixturePaint", Publisher = "Example", IsRegistered = true,
        RegistryPath = new ReinstalledProduct().FullName
    };
    private readonly InventorySnapshot _snapshot = new([new ApplicationUninstallerEntry { DisplayName = "Other" }], true);
    private DirectoryInfo Profile => _root.CreateSubdirectory(_app.DisplayName);

    [TestCleanup]
    public void Cleanup() => _root.Delete(true);

    private sealed class FolderAction(DirectoryInfo path, ApplicationUninstallerEntry app, IJunkSource source)
        : FileSystemJunk(path, app, source)
    {
        internal int Calls { get; private set; }
        internal override void Delete() => Calls++;
    }

    private CleanupReview Review(bool extended = false) => new(_snapshot, report =>
        JunkManager.ScanWith([_app], _snapshot.Entries.ToList(), _ => { },
            extended ? [new CommonDriveJunkScanner([_root.FullName])] :
                [new ApplicationDataHints([_app], [_root.FullName])], report), afterUninstall: !extended);

    [TestMethod, TestCategory("BCU-101")]
    [DataRow(false)]
    [DataRow(true)]
    public void AnExactNameAloneLeavesTheWholeDirectoryAvailableButUnchecked(bool extended)
    {
        File.WriteAllText(Path.Combine(Profile.FullName, "other.txt"), "unknown origin");
        var review = Review(extended);
        var folder = review.Candidates.Single();
        Assert.IsEmpty(CleanupSelection.Recommended(review.Candidates));
        Assert.IsEmpty(review.AutomaticItems);
        Assert.IsTrue(review.TryBeginRemoval(_snapshot, [folder], () => { }));
    }

    [TestMethod]
    [TestCategory("BCU-87")]
    [DataRow("Code Cache", "js")]
    [DataRow("Code Cache", "JS")]
    [DataRow("code cache", "js")]
    [DataRow("CODE CACHE", "WASM")]
    [DataRow("Code Cache", "Wasm")]
    public void UnrecognizedCodeRecordsKeepParentsOptionalAndOtherFoldersIndependent(string cache, string language)
    {
        var profile = Profile;
        var location = profile.CreateSubdirectory(Path.Combine(cache, language));
        var data = Path.Combine(location.FullName, "0123456789abcdef_0");
        File.WriteAllText(data, "personal document");
        var independent = profile.CreateSubdirectory("Logs");
        var review = Review();
        Assert.IsEmpty(review.Warnings);
        CollectionAssert.AreEquivalent(new[] { profile.FullName, location.Parent!.FullName, independent.FullName },
            review.Candidates.Select(item => item.GetDisplayName()).ToArray());
        Assert.IsEmpty(review.AutomaticItems);
        Assert.IsEmpty(CleanupSelection.Recommended(review.Candidates));
        var logs = review.Candidates.Single(item => item.GetDisplayName() == independent.FullName);
        Assert.IsTrue(review.TryBeginRemoval(_snapshot, [logs], () => { }));
        Assert.IsTrue(File.Exists(data));
    }

    [TestMethod]
    [TestCategory("BCU-86")]
    [TestCategory("BCU-101")]
    [DataRow("locked", true)]
    [DataRow("locked", false)]
    [DataRow("invalid header", true)]
    [DataRow("invalid header", false)]
    [DataRow("journal", true)]
    [DataRow("journal", false)]
    [DataRow("unchanged", true)]
    [DataRow("unchanged", false)]
    public void ChildEligibilityIsRequiredAtApprovalAndExecution(string change, bool extended)
    {
        var file = Path.Combine(Profile.CreateSubdirectory("images").FullName, "preview-cache.sqlite");
        var data = new byte[512];
        "SQLite format 3\0"u8.CopyTo(data);
        File.WriteAllBytes(file, data);
        var pending = Review(extended);
        var directory = (FileSystemJunk)pending.Candidates.Single();
        var action = new FolderAction((DirectoryInfo)directory.Path, _app, directory.Source!);
        var approved = new CleanupReview(_snapshot, _ => [action], afterUninstall: !extended);
        Assert.IsTrue(approved.TryBeginRemoval(_snapshot, [action], () => { }));

        if (change == "invalid header")
        {
            var original = FileSystemGuard.ReadIdentity(file, false);
            var stamp = File.GetLastWriteTimeUtc(file);
            data[0] = 0;
            File.WriteAllBytes(file, data);
            File.SetLastWriteTimeUtc(file, stamp);
            Assert.AreEqual(original, FileSystemGuard.ReadIdentity(file, false));
        }
        if (change == "journal") File.WriteAllText(file + "-wal", "pending");
        using var locked = change == "locked" ? File.Open(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None) : null;
        var valid = change == "unchanged";
        var fresh = Review(extended);
        Assert.AreEqual(change == "locked" ? 0 : 1, fresh.Candidates.Count);
        Assert.IsEmpty(CleanupSelection.Recommended(fresh.Candidates));
        Assert.IsEmpty(fresh.AutomaticItems);
        int invalidations = 0;
        Assert.AreEqual(valid, pending.TryBeginRemoval(_snapshot, pending.Candidates, () => invalidations++));
        Assert.AreEqual(valid ? 1 : 0, invalidations);
        if (valid) approved.Process(action);
        else Assert.Throws<IOException>(() => approved.Process(action));
        Assert.AreEqual(valid ? 1 : 0, action.Calls);
        Assert.AreEqual(action.Calls, approved.RemovedCount);
        Assert.IsTrue(File.Exists(file));
    }

    [TestMethod]
    [TestCategory("BCU-101")]
    [DataRow("photos-cache.sqlite", "")]
    [DataRow("photos-cache.sqlite3", "-wal")]
    [DataRow("photos-cache.DB", "-shm")]
    [DataRow("photos-cache.db", "-journal")]
    [DataRow(@"Code Cache\js\0123456789abcdef_0", "")]
    [DataRow(@"CODE CACHE\JS\0123456789ABCDEF_0", "")]
    [DataRow(@"Code Cache\wasm\0123456789AbCdEf_1", "")]
    public void BothModesKeepAmbiguousCachesManualIncludingTheirParents(string name, string journal)
    {
        var file = Path.Combine(Profile.FullName, name);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "unrecognized data");
        if (!string.IsNullOrEmpty(journal)) File.WriteAllText(file + journal, "pending");

        foreach (var extended in new[] { false, true })
        {
            var review = Review(extended);
            Assert.IsEmpty(review.Warnings);
            Assert.IsEmpty(review.AutomaticItems);
            Assert.IsEmpty(CleanupSelection.Recommended(review.Candidates));
            Assert.IsTrue(review.Candidates.Any(item => item.GetDisplayName() == Profile.FullName));
            Assert.IsTrue(review.TryBeginRemoval(_snapshot, review.Candidates, () => { }));
            Assert.AreEqual(Profile.FullName, review.Actions.Single().GetDisplayName());
        }
        Assert.IsTrue(File.Exists(file));
    }

    [TestMethod]
    [TestCategory("BCU-101")]
    [DataRow(true)]
    [DataRow(false)]
    public void LockedJournalPreventsRemovingThePair(bool extended)
    {
        var db = Path.Combine(Profile.FullName, "images-cache.db");
        File.WriteAllText(db, "unknown database");
        File.WriteAllText(db + "-wal", "pending");
        var review = Review(extended);
        Assert.HasCount(1, review.Candidates);
        using var writer = File.Open(db + "-wal", FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Assert.IsEmpty(Review(extended).Candidates);
        Assert.IsFalse(review.TryBeginRemoval(_snapshot, review.Candidates, () => Assert.Fail()));
    }

    [TestMethod]
    [TestCategory("BCU-102")]
    [DataRow(true)]
    [DataRow(false)]
    public void UnrecognizedRecordMustRemainUnchangedEvenWhenManuallySelected(bool extended)
    {
        var directory = Profile.CreateSubdirectory(@"Code Cache\js");
        var path = Path.Combine(directory.FullName, "0123456789ABCDEF_0");
        File.WriteAllText(path, "initial");
        var fresh = Review(extended);
        var candidate = (FileSystemJunk)fresh.Candidates.Single(c => c.GetDisplayName() == Profile.FullName);
        var action = new FolderAction(Profile, _app, candidate.Source!);
        var approved = new CleanupReview(_snapshot, _ => [action], afterUninstall: !extended);
        Assert.IsTrue(approved.TryBeginRemoval(_snapshot, [action], () => { }));
        var stamp = File.GetLastWriteTimeUtc(path);
        File.WriteAllText(path, "altered");
        File.SetLastWriteTimeUtc(path, stamp);
        Assert.IsFalse(fresh.TryBeginRemoval(_snapshot, fresh.Candidates, () => Assert.Fail()));
        Assert.Throws<IOException>(() => approved.Process(action));
        Assert.AreEqual(0, action.Calls);
    }

    [TestMethod, TestCategory("BCU-101")]
    [DataRow(false)]
    [DataRow(true)]
    public void BothScannerOrdersRetainTheConfirmedInstallation(bool locationFirst)
    {
        _app.InstallLocation = Profile.FullName;
        var location = new InstallLocationScanner([]);
        var name = new CommonDriveJunkScanner([_root.FullName]);
        var review = new CleanupReview(_snapshot, report => JunkManager.ScanWith(
            [_app], _snapshot.Entries.ToList(), _ => { }, locationFirst ? [location, name] : [name, location], report));

        Assert.IsEmpty(review.Warnings);
        var item = review.Candidates.Single();
        Assert.AreSame(location, item.Source);
        Assert.AreSame(item, CleanupSelection.Recommended(review.Candidates).Single());
        _app.InstallLocation = _root.CreateSubdirectory("Relocated").FullName;
        Assert.IsFalse(review.TryBeginRemoval(_snapshot, [item], () => Assert.Fail()));
    }

    [TestMethod, TestCategory("BCU-101")]
    [DataRow("added")]
    [DataRow("restored timestamp")]
    [DataRow("locked")]
    public void InstallationChangesBlockApprovalAndExecution(string change)
    {
        var folder = Profile;
        _app.InstallLocation = folder.FullName;
        var path = Path.Combine(folder.FullName, "images-cache.db");
        File.WriteAllText(path, "initial");
        var counter = new FolderAction(folder, _app, new InstallLocationScanner([]));
        var pending = new CleanupReview(_snapshot, _ => [counter]);
        var approved = new CleanupReview(_snapshot, _ => [counter]);
        Assert.IsTrue(approved.TryBeginRemoval(_snapshot, [counter], () => { }));
        if (change == "added") File.WriteAllText(path + "-wal", "pending");
        if (change == "restored timestamp")
        {
            var stamp = File.GetLastWriteTimeUtc(path);
            File.WriteAllText(path, "altered");
            File.SetLastWriteTimeUtc(path, stamp);
        }
        using var writer = change == "locked" ? File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None) : null;
        var accepted = pending.TryBeginRemoval(_snapshot, [counter], () => { });
        Assert.Throws<IOException>(() => approved.Process(counter));
        Assert.AreEqual(0, counter.Calls);
        Assert.IsFalse(accepted);
    }

    [TestMethod, TestCategory("BCU-101")]
    public void AReplacedFileBlocksTheBatchBeforeInvalidation()
    {
        var path = Path.Combine(Profile.FullName, "state.bin");
        File.WriteAllText(path, "initial");
        var item = new FileSystemJunk(new FileInfo(path), _app, null);
        var sibling = new FolderAction(_root.CreateSubdirectory("OtherFolder"), _app, new CommonDriveJunkScanner([]));
        var review = new CleanupReview(_snapshot, _ => [sibling, item]);
        Assert.HasCount(2, review.Candidates);
        File.Copy(path, path + ".tmp");
        File.Move(path + ".tmp", path, true);
        Assert.IsFalse(review.TryBeginRemoval(_snapshot, [sibling, item], () => Assert.Fail()));
        Assert.IsTrue(review.TryBeginRemoval(_snapshot, [sibling], () => { }));
    }
}
