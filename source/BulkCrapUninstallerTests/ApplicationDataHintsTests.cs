using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Junk;
using UninstallTools.Junk.Containers;
using UninstallTools.Junk.Finders.Drive;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class ApplicationDataHintsTests
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("bcu-data-");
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
    public void OnlyExactNamesAndPublisherChildrenAreOfferedUnchecked()
    {
        var direct = _root.CreateSubdirectory("ExampleEditor");
        var nested = _root.CreateSubdirectory(@"Northwind\ExampleEditor");
        _root.CreateSubdirectory("ExampleEditor Plus");
        _root.CreateSubdirectory(@"Another\ExampleEditor");
        _root.CreateSubdirectory(@"Northwind\Example");
        var found = Scanner().FindJunk(_app).ToArray();
        CollectionAssert.AreEquivalent(new[] { direct.FullName, nested.FullName },
            found.Select(item => item.GetDisplayName()).ToArray());
        Assert.IsTrue(found.All(item => JunkManager.IsTargetedResult(item) && JunkManager.IsNameHint(item) &&
            !item.Confidence.HasDirectEvidence));
    }

    [TestMethod]
    public void ExistingAndBatchOwnersAndActiveRegistrationsBlockSuggestions()
    {
        _root.CreateSubdirectory("ExampleEditor");
        var sibling = new ApplicationUninstallerEntry { DisplayName = "ExampleEditor Plus" };
        var scan = Scanner();
        Assert.HasCount(1, scan.FindJunk(_app));
        Assert.IsEmpty(Scanner(sibling).FindJunk(_app));
        scan.Setup([sibling]);
        Assert.IsEmpty(scan.FindJunk(_app));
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
    public void SameProductAndPublisherCanBeReviewedUnlessAnotherAppUsesTheBrand()
    {
        _app.Publisher = _app.DisplayName;
        _root.CreateSubdirectory(_app.DisplayName);
        Assert.HasCount(1, Scanner().FindJunk(_app));
        _other.Publisher = _app.Publisher;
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
