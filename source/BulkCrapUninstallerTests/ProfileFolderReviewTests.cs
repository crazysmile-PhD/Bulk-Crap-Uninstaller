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

    private CleanupReview Review() => new(_snapshot, report =>
        JunkManager.ScanWith([_app], _snapshot.Entries.ToList(), _ => { },
            [new ApplicationDataHints([_app], [_root.FullName])], report), afterUninstall: true);

    [TestMethod]
    [TestCategory("BCU-87")]
    [DataRow("Code Cache", "js")]
    [DataRow("Code Cache", "JS")]
    [DataRow("code cache", "js")]
    [DataRow("CODE CACHE", "WASM")]
    [DataRow("Code Cache", "Wasm")]
    public void InvalidCodeRecordsBlockOnlyTheirContainingFolders(string cache, string language)
    {
        var profile = Profile;
        var location = profile.CreateSubdirectory(Path.Combine(cache, language));
        var data = Path.Combine(location.FullName, "0123456789abcdef_0");
        File.WriteAllText(data, "personal document");
        var independent = profile.CreateSubdirectory("Logs");
        var review = Review();
        Assert.IsEmpty(review.Warnings);
        Assert.AreEqual(independent.FullName, review.Candidates.Single().GetDisplayName());
        Assert.IsTrue(review.TryBeginRemoval(_snapshot, review.Candidates, () => { }));
        Assert.IsTrue(File.Exists(data));
    }

    [TestMethod]
    [TestCategory("BCU-86")]
    [DataRow("locked")]
    [DataRow("invalid header")]
    [DataRow("journal")]
    [DataRow("unchanged")]
    public void ChildEligibilityIsRequiredAtApprovalAndExecution(string change)
    {
        var file = Path.Combine(Profile.CreateSubdirectory("images").FullName, "preview-cache.sqlite");
        var data = new byte[512];
        "SQLite format 3\0"u8.CopyTo(data);
        File.WriteAllBytes(file, data);
        var pending = Review();
        var directory = (FileSystemJunk)pending.Candidates.Single();
        var action = new FolderAction((DirectoryInfo)directory.Path, _app, directory.Source!);
        var approved = new CleanupReview(_snapshot, _ => [action], afterUninstall: true);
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
        Assert.AreEqual(valid, Review().Candidates.Count == 1);
        int invalidations = 0;
        Assert.AreEqual(valid, pending.TryBeginRemoval(_snapshot, pending.Candidates, () => invalidations++));
        Assert.AreEqual(valid ? 1 : 0, invalidations);
        if (valid) approved.Process(action);
        else Assert.Throws<IOException>(() => approved.Process(action));
        Assert.AreEqual(valid ? 1 : 0, action.Calls);
        Assert.AreEqual(action.Calls, approved.RemovedCount);
        Assert.IsTrue(File.Exists(file));
    }
}
