using System;
using System.Collections.Generic;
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
internal sealed class BatchCleanupTests
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("bcu-batch-");
    private readonly ApplicationUninstallerEntry _first = new() { DisplayName = "ExampleEditor" };
    private readonly ApplicationUninstallerEntry _second = new() { DisplayName = "FictionalBrowser" };

    [TestCleanup]
    public void Cleanup() => _root.Delete(true);

    [TestMethod]
    public void AFolderNameCanContainDotsWithoutBeingAFileExtension()
    {
        _first.DisplayName = "Art.Studio";
        var product = _root.CreateSubdirectory(_first.DisplayName);
        var scanner = new CommonDriveJunkScanner([_root.FullName]);
        scanner.Setup([_first]);
        var item = scanner.FindJunk(_first).Single();
        Assert.AreEqual(product.FullName, item.GetDisplayName());
        Assert.IsTrue(item.Confidence.ConfidenceParts.Contains(ConfidenceRecords.ProductNamePerfectMatch));
    }

    [TestMethod]
    public void NeitherACustomRootNorItsParentCanBeOfferedAsAdditionalJunk()
    {
        var programs = _root.CreateSubdirectory("Programs");
        var sibling = _root.CreateSubdirectory("ProgramsPlus");
        foreach (var directory in new[] { _root, programs, sibling })
            _first.AdditionalJunk.Add(new FileSystemJunk(directory, _first, null));
        var candidates = JunkManager.FindJunk([_first], [_first], _ => { }, Array.Empty<IJunkCreator>(),
            error => Assert.Fail(error.Message), [programs.FullName + "\\"]);
        Assert.AreEqual(sibling.FullName, candidates.Single().GetDisplayName());
    }

    [TestMethod]
    public void EmptyFolderBonusCannotPreselectAnApproximateNameOrAnotherAppsName()
    {
        _root.CreateSubdirectory("ExampleEditox");
        var scanner = new CommonDriveJunkScanner([_root.FullName]);
        scanner.Setup([_first]);
        var fuzzy = scanner.FindJunk(_first).Single();
        Assert.IsTrue(fuzzy.Confidence.ConfidenceParts.Contains(ConfidenceRecords.ProductNameDodgyMatch));
        Assert.IsTrue(fuzzy.Confidence.GetConfidence() < ConfidenceLevel.Good);

        _root.CreateSubdirectory(_first.DisplayName);
        _second.DisplayName = "exampleeditor Professional";
        scanner.Setup([_first, _second]);
        var shared = scanner.FindJunk(_first).Single(item => item.GetDisplayName().EndsWith(_first.DisplayName, StringComparison.Ordinal));
        Assert.IsTrue(shared.Confidence.GetConfidence() < ConfidenceLevel.Good);
    }

    [TestMethod]
    public void DirectorySnapshotIsSharedWithinOneScanOnly()
    {
        var first = _root.CreateSubdirectory(_first.DisplayName);
        var second = _root.CreateSubdirectory(_second.DisplayName);
        var scanner = new CommonDriveJunkScanner([_root.FullName, _root.FullName + "\\"]);
        scanner.Setup([_first, _second]);
        var firstResult = scanner.FindJunk(_first).Single();
        Assert.AreSame(_first, firstResult.Application);
        Assert.AreEqual(first.FullName, firstResult.GetDisplayName());

        var addedLater = _root.CreateSubdirectory(@"Vendor\FictionalBrowser");
        var secondResult = scanner.FindJunk(_second).Single();
        Assert.AreSame(_second, secondResult.Application);
        Assert.AreEqual(second.FullName, secondResult.GetDisplayName());

        scanner.Setup([_second]);
        CollectionAssert.AreEquivalent(new[] { second.FullName, addedLater.FullName },
            scanner.FindJunk(_second).Select(item => item.GetDisplayName()).ToArray());
    }

    [TestMethod]
    public void FailedRootDoesNotHideHealthyRootsOrPermitDeletion()
    {
        var invalid = Path.Combine(_root.FullName, "fixture.txt");
        File.WriteAllText(invalid, "fixture");
        var valid = _root.CreateSubdirectory(_first.DisplayName);
        var scanner = new CommonDriveJunkScanner([invalid, _root.FullName]);
        var inventory = new[] { _first, _second };
        var snapshot = new InventorySnapshot(inventory, true);
        var review = new CleanupReview(snapshot, warn =>
            JunkManager.FindJunk(inventory, inventory, _ => { }, [scanner], warn));

        Assert.HasCount(1, review.Warnings);
        Assert.AreEqual(valid.FullName, review.Candidates.Single().GetDisplayName());
        Assert.IsFalse(review.CanDelete(snapshot));
    }

    [TestMethod]
    public void DirectoryEnumerationHonorsCancellationAndCanRestart()
    {
        _root.CreateSubdirectory(_first.DisplayName);
        var scanner = new CommonDriveJunkScanner([_root.FullName]);
        scanner.Setup([_first], error => Assert.Fail(error.Message), _ => throw new OperationCanceledException());
        Assert.Throws<OperationCanceledException>(() => scanner.FindJunk(_first).ToList());
        scanner.Setup([_first]);
        Assert.AreEqual(1, scanner.FindJunk(_first).Count());
    }

    [TestMethod]
    public void UnmatchedChildrenAndFilesPreventTheEmptyDirectoryBonus()
    {
        var product = _root.CreateSubdirectory(_first.DisplayName);
        var scanner = new CommonDriveJunkScanner([_root.FullName]);
        bool HasBonus()
        {
            scanner.Setup([_first]);
            return scanner.FindJunk(_first).Single().Confidence.ConfidenceParts.Contains(ConfidenceRecords.AllSubdirsMatched);
        }
        Assert.IsTrue(HasBonus());
        var file = Path.Combine(product.FullName, "document.txt");
        File.WriteAllText(file, "fixture");
        Assert.IsFalse(HasBonus());
        File.Delete(file);
        product.CreateSubdirectory("Common Files");
        Assert.IsFalse(HasBonus());
    }

    [TestMethod]
    public void ExecutablesAndRegistryAliasesProtectOtherProducts()
    {
        var shared = _root.CreateSubdirectory("Shared");
        var sibling = _root.CreateSubdirectory("SharedPlus");
        _second.SortedExecutables = [Path.Combine(shared.FullName, "bin", "second.exe")];
        _second.RegistryPath = @"HKCU\Software\Vendor\Shared";
        var guard = new CleanupOwnership([_first, _second]);
        Assert.IsFalse(guard.CanRemove(new FileSystemJunk(shared, _first, null)));
        Assert.IsTrue(guard.CanRemove(new FileSystemJunk(sibling, _first, null)));
        Assert.IsFalse(guard.CanRemove(new RegistryKeyJunk(@"HKEY_CURRENT_USER\Software\Vendor", _first, null)));
        Assert.IsFalse(guard.CanRemove(new RegistryValueJunk(@"HKEY_CURRENT_USER\Software\Vendor\Shared", "Name", _first, null)));
        Assert.IsTrue(guard.CanRemove(new RegistryKeyJunk(@"HKCU\Software\Vendor\SharedPlus", _first, null)));
    }

    [TestMethod]
    public void EqualDisplayLabelsDoNotMergeDistinctRegistryValues()
    {
        foreach (var name in new[] { "one", "two", "ONE" })
            _first.AdditionalJunk.Add(new RegistryValueJunk(@"HKEY_CURRENT_USER\Software\Fixture", name, _first, null)
            {
                DisplayValueName = "Same label"
            });

        var names = JunkManager.FindJunk([_first], [_first], _ => { }, Array.Empty<IJunkCreator>(),
            error => Assert.Fail(error.Message)).Cast<RegistryValueJunk>().Select(value => value.ValueName).ToArray();
        CollectionAssert.AreEqual(new[] { "one", "two" }, names);
    }
}
