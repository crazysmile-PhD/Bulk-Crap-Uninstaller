using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Junk;
using UninstallTools.Junk.Confidence;
using UninstallTools.Junk.Containers;
using UninstallTools.Junk.Finders.Drive;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class ApplicationDataHintsTests
{
    private readonly DirectoryInfo _root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "bcu-data-" + Guid.NewGuid().ToString("N")));
    private readonly ReinstalledProduct _registration = new();
    private readonly ApplicationUninstallerEntry _app = new() { DisplayName = "ExampleEditor", Publisher = "Northwind" };
    private readonly ApplicationUninstallerEntry _other = new() { DisplayName = "Music Player" };

    [TestInitialize]
    public void Initialize()
    {
        _app.RegistryPath = _registration.FullName;
        _app.IsRegistered = true;
    }

    [TestCleanup]
    public void Cleanup()
    {
        _registration.Cleanup();
        _root.Delete(true);
    }

    private ApplicationDataHints Scanner(params ApplicationUninstallerEntry[] batch)
    {
        var scan = new ApplicationDataHints([_app, .. batch], [_root.FullName]);
        scan.Setup([_other]);
        return scan;
    }

    [TestMethod]
    public void RelatedNamesAndPublisherChildrenAreOfferedForReview()
    {
        var direct = _root.CreateSubdirectory("ExampleEditor");
        var nested = _root.CreateSubdirectory(@"Northwind\ExampleEditor");
        var related = _root.CreateSubdirectory("ExampleEditor Plus");
        _root.CreateSubdirectory(@"Another\ExampleEditor");
        var partial = _root.CreateSubdirectory(@"Northwind\Example");
        var found = Scanner().FindJunk(_app).ToArray();
        CollectionAssert.AreEquivalent(new[] { direct.FullName, nested.FullName, related.FullName, partial.FullName },
            found.Select(item => item.GetDisplayName()).ToArray());
        Assert.IsTrue(found.All(item => JunkManager.IsTargetedResult(item) && JunkManager.IsNameHint(item) &&
            !item.Confidence.HasDirectEvidence && !item.Confidence.Recommended));
        int Score(DirectoryInfo dir) => found.Single(item => item.GetDisplayName() == dir.FullName).Confidence.RawConfidence;
        Assert.IsTrue(Score(nested) > Score(direct));
        Assert.IsTrue(Score(direct) > Score(related));
    }

    [TestMethod]
    public void SimilarNamesReduceConfidenceButOnlyActiveOrProtectedTargetsBlockReview()
    {
        _root.CreateSubdirectory("ExampleEditor");
        var sibling = new ApplicationUninstallerEntry { DisplayName = "ExampleEditor Plus" };
        var scan = Scanner();
        Assert.HasCount(1, scan.FindJunk(_app));
        Assert.IsTrue(Scanner(sibling).FindJunk(_app).Single().Confidence.Contains(ConfidenceRecords.UsedBySimilarNamedApp));
        scan.Setup([sibling]);
        Assert.IsTrue(scan.FindJunk(_app).Single().Confidence.Contains(ConfidenceRecords.UsedBySimilarNamedApp));
        _app.IsProtected = true;
        Assert.IsEmpty(Scanner().FindJunk(_app));
        _app.IsProtected = false;
        _app.IsRegistered = false;
        Assert.IsEmpty(Scanner().FindJunk(_app));
        _app.IsRegistered = true;
        _registration.Register();
        Assert.IsEmpty(Scanner().FindJunk(_app));
    }

    [TestMethod]
    public void SharedBrandRemainsAnUncheckedHint()
    {
        _app.Publisher = _app.DisplayName;
        _root.CreateSubdirectory(_app.DisplayName);
        Assert.HasCount(1, Scanner().FindJunk(_app));
        _other.Publisher = _app.Publisher;
        var hint = Scanner().FindJunk(_app).Single();
        Assert.IsTrue(hint.Confidence.Contains(ConfidenceRecords.UsedBySimilarNamedApp));
        Assert.IsFalse(hint.Confidence.HasDirectEvidence);
    }

    [TestMethod]
    public void ProtectedProfilesStillExposeSeparateCacheDirectories()
    {
        var cache = _root.CreateSubdirectory(@"ExampleEditor\Cache");
        var compiled = _root.CreateSubdirectory(@"ExampleEditor\CachedData");
        var content = compiled.CreateSubdirectory(@"version\chrome\js");
        var draft = _root.CreateSubdirectory(@"ExampleEditor\Backups");
        File.WriteAllText(Path.Combine(draft.FullName, "unsaved.md"), "keep");
        File.WriteAllText(Path.Combine(content.FullName, "entry"), "compiled");
        var inventory = new InventorySnapshot([_other], true);
        var review = new CleanupReview(inventory, _ => Scanner().FindJunk(_app), afterUninstall: true);
        Assert.IsEmpty(review.AutomaticItems);
        Assert.IsEmpty(review.Warnings);
        CollectionAssert.AreEquivalent(new[] { cache.FullName, compiled.FullName },
            review.Candidates.Select(item => item.GetDisplayName()).ToArray());
    }

    [TestMethod]
    public void BrowserProfilesMatchNormalizedPublisherAndProductNamesWithoutTargetingThePublisher()
    {
        _app.Publisher = "Northwind Software";
        _app.DisplayName = "Explorer";
        var product = _root.CreateSubdirectory(@"NorthwindSoftware\Explorer-Browser");
        var first = product.CreateSubdirectory(@"User Data\Default\Cache");
        var second = product.CreateSubdirectory(@"User Data\Profile 4\GPUCache");
        product.CreateSubdirectory(@"User Data\Default\Session Storage");
        product.CreateSubdirectory(@"User Data\Other\Cache");
        _root.CreateSubdirectory(@"NorthwindSoftware\Editor\User Data\Default\Cache");
        var inventory = new InventorySnapshot([_other], true);
        var review = new CleanupReview(inventory, _ => Scanner().FindJunk(_app), afterUninstall: true);
        Assert.IsEmpty(review.AutomaticItems);
        CollectionAssert.AreEquivalent(new[] { first.FullName, second.FullName },
            review.Candidates.Select(item => item.GetDisplayName()).ToArray());
    }

    [TestMethod]
    public void InstalledCompileCacheIsASeparateChoiceEvenWhenTheWholeInstallCannotBeReviewed()
    {
        var install = _root.CreateSubdirectory("ExampleEditor");
        _app.InstallLocation = install.FullName;
        var cache = install.CreateSubdirectory(@"resources\app\node-compile-cache");
        install.CreateSubdirectory("Projects");
        var inventory = new InventorySnapshot([_other], true);
        var review = new CleanupReview(inventory, _ => Scanner().FindJunk(_app), afterUninstall: true);
        Assert.IsEmpty(review.AutomaticItems);
        Assert.AreEqual(cache.FullName, review.Candidates.Single().GetDisplayName());
        _app.InferInstallLocation(install.FullName);
        Assert.IsEmpty(Scanner().FindJunk(_app));
    }

    [TestMethod]
    public void UnreviewableOptionalDataCannotBeSelectedOrBlockAnIndependentItem()
    {
        var folder = _root.CreateSubdirectory(_app.DisplayName);
        for (var i = 0; i < 34; i++) folder = folder.CreateSubdirectory("x");
        var valid = _root.CreateSubdirectory(@"Northwind\ExampleEditor");
        var inventory = new InventorySnapshot([_other], true);
        var items = Scanner().FindJunk(_app).ToArray();
        Assert.HasCount(2, items);
        var review = new CleanupReview(inventory, _ => items, afterUninstall: true);
        Assert.AreEqual(valid.FullName, review.Candidates.Single().GetDisplayName());
        Assert.IsFalse(review.TryBeginRemoval(inventory, items, () => Assert.Fail()));
        Assert.IsTrue(review.TryBeginRemoval(inventory, review.Candidates, () => { }));
    }

    [TestMethod]
    public void DeepReviewRejectsEvenDirectEvidenceIfTheAppReturns()
    {
        var file = new FileInfo(Path.Combine(_root.FullName, "example.txt"));
        File.WriteAllText(file.FullName, "test");
        var item = new FileSystemJunk(file, _app, null);
        var inventory = new InventorySnapshot([_other], true);
        var review = new CleanupReview(inventory, _ => [item], afterUninstall: true);
        Assert.IsTrue(review.TryBeginRemoval(inventory, [item], () => { }));
        _registration.Register();
        Assert.Throws<IOException>(() => review.Process(item));
        Assert.IsTrue(File.Exists(file.FullName));
    }

    [TestMethod]
    public void NeverSuggestAnInstallationParentOrACommonDataRoot()
    {
        var folder = _root.CreateSubdirectory(_app.DisplayName);
        _app.InstallLocation = folder.FullName;
        Assert.IsEmpty(Scanner().FindJunk(_app));
        _app.InstallLocation = Path.Combine(folder.FullName, "Client");
        Assert.IsEmpty(Scanner().FindJunk(_app));
        _app.InstallLocation = null;
        foreach (var name in new[] { "Programs", "Packages", "Cache", "Package Cache", "Temp", "User Data" })
        {
            _app.DisplayName = name;
            _root.CreateSubdirectory(name);
            Assert.IsEmpty(Scanner().FindJunk(_app));
        }
    }

    [TestMethod]
    public void SharedDescendantPreventsCleanupEvenWithAnExactProductName()
    {
        var folder = _root.CreateSubdirectory(_app.DisplayName);
        _other.InstallLocation = folder.CreateSubdirectory("Other").FullName;
        var found = JunkManager.ScanWith([_app], [_other], _ => { }, [Scanner()], ex => Assert.Fail(ex.Message));
        Assert.IsEmpty(found);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ReinstallationOrChangedContentsAbortAnApprovedRemoval(bool reinstall)
    {
        var folder = _root.CreateSubdirectory(_app.DisplayName);
        var file = Path.Combine(folder.FullName, "settings.ini");
        File.WriteAllText(file, "initial");
        var inventory = new InventorySnapshot([_other], true);
        var review = new CleanupReview(inventory, _ => Scanner().FindJunk(_app));
        var candidate = Assert.IsInstanceOfType<FileSystemJunk>(review.Candidates.Single());
        Assert.IsFalse(review.TryBeginRemoval(inventory, [], () => Assert.Fail()));
        Assert.IsTrue(review.TryBeginRemoval(inventory, [candidate], () => { }));
        if (reinstall) _registration.Register();
        else File.AppendAllText(file, "changed");
        Assert.Throws<IOException>(() => review.Process(candidate));
        Assert.AreEqual(0, review.RemovedCount);
        Assert.IsTrue(File.Exists(file));
    }
}
