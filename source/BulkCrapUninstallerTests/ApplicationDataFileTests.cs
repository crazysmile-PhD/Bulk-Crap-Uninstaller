using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Junk;
using UninstallTools.Junk.Finders.Drive;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class ApplicationDataFileTests
{
    private readonly DirectoryInfo _root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "bcu-profile-files-" + Guid.NewGuid().ToString("N")));
    private readonly ReinstalledProduct _registration = new();
    private readonly ApplicationUninstallerEntry _app = new() { DisplayName = "ExamplePaint", Publisher = "Northwind" };
    private readonly InventorySnapshot _snapshot = new([new ApplicationUninstallerEntry { DisplayName = "Other" }], true);

    [TestCleanup]
    public void Cleanup()
    {
        _registration.Cleanup();
        _root.Delete(true);
    }

    private CleanupReview Review(bool enabled = true)
    {
        _app.RegistryPath = _registration.FullName;
        _app.IsRegistered = true;
        var scanner = new ApplicationDataHints([_app], [Path.Combine(_root.FullName, "Roaming"), Path.Combine(_root.FullName, "Local")])
        {
            IncludeProfileData = enabled
        };
        return new CleanupReview(_snapshot, report => JunkManager.ScanWith([_app], _snapshot.Entries.ToList(),
            _ => { }, [scanner], report), afterUninstall: true);
    }

    private string Create(string leaf)
    {
        var path = Path.Combine(_root.FullName, leaf);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "example");
        return path;
    }

    [TestMethod]
    public void MixedProfileRetainsDraftAndOffersIndividualUncheckedFiles()
    {
        const string product = @"Roaming\ExamplePaint\";
        var expected = new[]
        {
            Create(product + "display.ini"), Create(product + "settings.cfg"), Create(product + "activity.log"),
            Create(product + "version.dat"), Create(product + "ExamplePaint-settings.txt"),
            Create(product + "ExamplePaint_2_Default_Resources.bundle")
        };
        foreach (var file in new[] { "field-notes.txt", "notes.md", "Other-settings.txt", "my-brushes.bundle",
                     "unsaved.cfg", "recovery.ini", "Draft.log", @"My Projects\settings.ini", "version.dat.bak" })
            Create(product + file);
        Assert.IsEmpty(Review(false).Candidates);
        var review = Review();
        Assert.IsEmpty(review.Warnings);
        Assert.IsEmpty(review.AutomaticItems);
        Assert.IsTrue(review.Candidates.All(item => !item.Confidence.Recommended && !item.Confidence.HasDirectEvidence));
        CollectionAssert.AreEquivalent(expected, review.Candidates.Select(item => item.GetDisplayName()).ToArray());
        var selected = review.Candidates.Single(item => item.GetDisplayName() == expected[0]);
        Assert.IsTrue(review.TryBeginRemoval(_snapshot, [selected], () => { }));
        File.AppendAllText(expected[0], "changed since review");
        Assert.Throws<IOException>(() => review.Process(selected));
        Assert.IsTrue(File.Exists(expected[0]));
    }

    [TestMethod]
    public void UnrecognizedCacheRecordsLeaveBothParentChoicesUnchecked()
    {
        Create(@"Roaming\ExamplePaint\Code Cache\js\0123456789abcdef_0");
        var log = Create(@"Roaming\ExamplePaint\product.log");
        var review = Review();
        Assert.IsEmpty(review.Warnings);
        var profile = Path.GetDirectoryName(log)!;
        CollectionAssert.AreEquivalent(new[] { log, profile, Path.Combine(profile, "Code Cache") },
            review.Candidates.Select(item => item.GetDisplayName()).ToArray());
        Assert.IsEmpty(CleanupSelection.Recommended(review.Candidates));
        Assert.IsEmpty(review.AutomaticItems);
        Assert.IsTrue(review.TryBeginRemoval(_snapshot, review.Candidates, () => { }));
    }

    [TestMethod]
    public void CompiledModuleMentioningUnsavedDoesNotHideAnIndependentCache()
    {
        var file = Create(@"Roaming\ExamplePaint\Cache\__pycache__\plugins\unsaved_view.cpython-314.opt-1.pyc");
        Create(@"Roaming\ExamplePaint\Session.sublime_session");
        Assert.IsEmpty(Review().Candidates);
        File.WriteAllBytes(file, [0x47, 0x0e, 13, 10, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0xe3, 0, 0, 0]);
        var review = Review();
        Assert.AreEqual(Path.Combine(_root.FullName, @"Roaming\ExamplePaint\Cache"),
            review.Candidates.Single().GetDisplayName());
        Assert.IsEmpty(review.AutomaticItems);
        Create(@"Roaming\ExamplePaint\Cache\__pycache__\plugins\unsaved_view.py");
        Assert.IsEmpty(Review().Candidates);
    }

    [TestMethod]
    public void OptionalCacheDatabaseAndSubfoldersAreIndependentOfDrafts()
    {
        Create(@"Roaming\ExamplePaint\Backups\draft.txt");
        var db = Create(@"Roaming\ExamplePaint\resourcecache.sqlite");
        var signature = new byte[512];
        "SQLite format 3\0"u8.CopyTo(signature);
        File.WriteAllBytes(db, signature);
        var unrecognized = Create(@"Roaming\ExamplePaint\notes-cache.db");
        var shared = Create(@"Roaming\ExamplePaint\User Data\component_cache\data");
        var nested = Create(@"Roaming\ExamplePaint\User Data\Default\filter-cache\data");
        var review = Review();
        CollectionAssert.AreEquivalent(new[] { db, unrecognized, Path.GetDirectoryName(shared), Path.GetDirectoryName(nested) },
            review.Candidates.Select(item => item.GetDisplayName()).ToArray());
        Assert.IsTrue(review.Candidates.All(item => !item.Confidence.Recommended));
        var choice = review.Candidates.Single(item => item.GetDisplayName() == db);
        Assert.IsTrue(review.TryBeginRemoval(_snapshot, [choice], () => { }));
        File.WriteAllText(db + "-wal", "active");
        Assert.Throws<IOException>(() => review.Process(choice));
        Assert.IsTrue(File.Exists(db));
        var fresh = Review();
        Assert.HasCount(3, fresh.Candidates);
        Assert.IsFalse(fresh.Candidates.Any(item => item.GetDisplayName() == db));
        var manual = fresh.Candidates.Single(item => item.GetDisplayName() == unrecognized);
        Assert.IsTrue(fresh.TryBeginRemoval(_snapshot, [manual], () => { }));
    }

    [TestMethod]
    [TestCategory("BCU-101")]
    [DataRow(true)]
    [DataRow(false)]
    public void ManualDatabaseHintStillRequiresTheReviewedFile(bool replace)
    {
        var db = Create(@"Roaming\ExamplePaint\photos-cache.db");
        var review = Review();
        var hint = review.Candidates.Single(item => item.GetDisplayName() == db);
        Assert.IsEmpty(CleanupSelection.Recommended(review.Candidates));
        Assert.IsEmpty(review.AutomaticItems);
        var stamp = File.GetLastWriteTimeUtc(db);
        if (replace)
        {
            File.Copy(db, db + ".tmp");
            File.Move(db + ".tmp", db, true);
        }
        else File.WriteAllText(db, "changed");
        File.SetLastWriteTimeUtc(db, stamp);
        Assert.IsFalse(review.TryBeginRemoval(_snapshot, [hint], () => Assert.Fail()));
        var fresh = Review();
        var updated = fresh.Candidates.Single(item => item.GetDisplayName() == db);
        Assert.IsTrue(fresh.TryBeginRemoval(_snapshot, [updated], () => { }));
    }

    [TestMethod]
    public void ThreeLetterExecutableMustMatchTheWholeFirstWord()
    {
        _app.DisplayName = "XYZ Media Editor";
        _app.CapturedRegistryExecutable = Path.Combine(_root.FullName, "xyz.exe");
        Create(@"Roaming\xyz\Backups\draft.txt");
        var settings = Create(@"Roaming\xyz\player.ini");
        var review = Review();
        Assert.AreEqual(settings, review.Candidates.Single().GetDisplayName());
        Assert.IsEmpty(review.AutomaticItems);
        _app.DisplayName = "XYZabc Media Editor";
        Assert.IsEmpty(Review().Candidates);
        _app.CapturedRegistryExecutable = null;
        _app.DisplayName = "XYZ Media Editor";
        Assert.IsEmpty(Review().Candidates);
    }

    [TestMethod]
    public void ReviewOnlyNamedSettingsInSiblingDataRoots()
    {
        _app.DisplayName = "ExamplePaint (x64)";
        Create(@"Roaming\ExamplePaint\Backups\draft.txt");
        var expected = new[] { Create(@"Local\examplepaintrc"), Create(@"Local\ExamplePaintdisplayrc"),
            Create(@"Local\ExamplePaint.log"), Create(@"Local\ExamplePaint-sysinfo.log") };
        Create(@"Local\ExamplePaint Plus.log");
        Create(@"Local\ExamplePaint.txt");
        Create(@"Local\ExamplePaint-secret.ini");
        var review = Review();
        Assert.IsEmpty(review.AutomaticItems);
        Assert.HasCount(expected.Length, review.Candidates);
        Assert.IsTrue(expected.ToHashSet(StringComparer.OrdinalIgnoreCase)
            .SetEquals(review.Candidates.Select(item => item.GetDisplayName())));
    }
}
