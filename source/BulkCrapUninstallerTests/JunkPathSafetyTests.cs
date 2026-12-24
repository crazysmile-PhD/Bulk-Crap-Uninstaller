using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Klocman;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Junk;
using UninstallTools.Junk.Confidence;
using UninstallTools.Junk.Containers;
using UninstallTools.Junk.Finders.Drive;
using UninstallTools.Junk.Finders.Misc;
using UninstallTools.Junk.Finders.Registry;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class JunkPathSafetyTests
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("bcu-junk-path-");
    private readonly ApplicationUninstallerEntry _first = new() { DisplayName = "ExampleEditor" };
    private readonly ApplicationUninstallerEntry _second = new() { DisplayName = "FictionalBrowser" };

    [TestCleanup]
    public void Cleanup() => _root.Delete(true);

    [TestMethod]
    public void ReparseAncestorsAreRejectedBeforeInspectingTheirChildren()
    {
        Assert.IsTrue(FileSystemGuard.HasLink(@"C:\Junction\Child", path => path switch
        {
            @"C:\" => FileAttributes.Directory,
            @"C:\Junction" => FileAttributes.Directory | FileAttributes.ReparsePoint,
            _ => throw new AssertFailedException("Followed a junction")
        }));
        Assert.AreEqual(FileAttributes.ReparsePoint, FileSystemGuard.ScanOptions(SearchOption.AllDirectories).AttributesToSkip);
    }

    [TestMethod]
    public void SamePathReplacementAndModifiedFileInvalidateTheReview()
    {
        var folder = _root.CreateSubdirectory("Candidate");
        var candidate = new FileSystemJunk(folder, null, null);
        candidate.ValidateForRemoval();
        Directory.Move(folder.FullName, Path.Combine(_root.FullName, "Old"));
        Directory.CreateDirectory(folder.FullName);
        Assert.Throws<IOException>(candidate.ValidateForRemoval);

        var file = new FileInfo(Path.Combine(_root.FullName, "fixture.txt"));
        File.WriteAllText(file.FullName, "example");
        var item = new FileSystemJunk(file, null, null);
        item.ValidateForRemoval();
        File.AppendAllText(file.FullName, " changed");
        Assert.Throws<IOException>(item.ValidateForRemoval);
    }

    [TestMethod]
    public void InstalledTreesProtectDescendantsAndFilesButAllowNestedSteamTargets()
    {
        var host = _root.CreateSubdirectory("Steam");
        var game = host.CreateSubdirectory(@"steamapps\common\Game");
        var cache = host.CreateSubdirectory(@"steamapps\shadercache\42");
        var shared = host.CreateSubdirectory("Shared");
        var file = new FileInfo(Path.Combine(shared.FullName, "data.txt"));
        File.WriteAllText(file.FullName, "fixture");
        var installed = new ApplicationUninstallerEntry { InstallLocation = host.FullName };
        var target = new ApplicationUninstallerEntry
        {
            InstallLocation = game.FullName, UninstallerKind = UninstallerType.Steam, RatingId = "Steam App 42"
        };
        var scanner = new CandidateScanner();
        foreach (FileSystemInfo path in new FileSystemInfo[] { host, game, shared, file })
            scanner.Items.Add(new FileSystemJunk(path, target, null));

        var found = JunkManager.FindJunk([target], new[] { installed, target }, _ => { }, [new SteamFactory(), scanner],
            error => Assert.Fail(error.Message)).Select(item => item.GetDisplayName()).ToArray();

        CollectionAssert.AreEquivalent(new[] { game.FullName, cache.FullName }, found);
    }

    [TestMethod]
    public void OrphanScannerOffersTheProductWithoutItsParent()
    {
        var product = _root.CreateSubdirectory(@"ExampleVendor\ExampleProduct");
        File.WriteAllText(Path.Combine(product.FullName, "data.txt"), "fixture");
        var scanner = new ProgramFilesOrphans([]);
        scanner.Setup([]);
        var found = scanner.FindAllJunk([_root]).Single();
        Assert.AreEqual(product.FullName, found.GetDisplayName());
    }

    [TestMethod]
    public void ShortcutMatchingRequiresACompletePathOrSteamId()
    {
        Assert.IsTrue(ShortcutJunk.PointsToLocation(@"C:\Apps\Foo\a.exe", @"c:\apps\foo", false));
        Assert.IsFalse(ShortcutJunk.PointsToLocation(@"C:\Apps\FooBar\a.exe", @"C:\Apps\Foo", false));
        Assert.IsFalse(ShortcutJunk.PointsToLocation(@"C:\Apps\Foo.exe.bak", @"C:\Apps\Foo.exe", true));
        Assert.IsFalse(ShortcutJunk.PointsToLocation(@"C:\Apps\Foo.exe", @"C:\", false));
        Assert.IsTrue(ShortcutJunk.PointsToSteamApp("steam://rungameid/42", 42));
        Assert.IsFalse(ShortcutJunk.PointsToSteamApp("steam://rungameid/420", 42));
        Assert.IsFalse(ShortcutJunk.PointsToSteamApp(@"C:\Steam\42\other.exe", 42));
    }

    [TestMethod]
    public void InvalidUninstallKeyIsNotReportedAsAbsent()
    {
        var target = new ApplicationUninstallerEntry { RegistryPath = @"INVALID_HIVE\Fixture" };
        Assert.Throws<ArgumentException>(() => new UninstallerKeySearcher().FindJunk(target).ToArray());
    }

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
    public void NeitherACustomRootNorItsParentCanBeOfferedByAScanner()
    {
        var programs = _root.CreateSubdirectory("Programs");
        var sibling = _root.CreateSubdirectory("ProgramsPlus");
        var scanner = new CandidateScanner();
        foreach (var directory in new[] { _root, programs, sibling })
            scanner.Items.Add(new FileSystemJunk(directory, _first, null));
        var candidates = JunkManager.FindJunk([_first], [_first], _ => { }, [scanner],
            error => Assert.Fail(error.Message), [programs.FullName + "\\"]);
        Assert.AreEqual(sibling.FullName, candidates.Single().GetDisplayName());
    }

    [TestMethod]
    [DataRow("")]
    [DataRow(@"C:\")]
    [DataRow("___")]
    public void MissingParentCannotIncreasePublisherConfidence(string parent)
    {
        _first.Publisher = "Example Vendor";
        Assert.IsFalse(ConfidenceGenerators.GenerateConfidence("ExampleEditor", 0, parent, 1, _first)
            .Contains(ConfidenceRecords.CompanyNameMatch));
        Assert.IsTrue(ConfidenceGenerators.GenerateConfidence("ExampleEditor", 0, @"C:\Example_Vendor\", 1, _first)
            .Contains(ConfidenceRecords.CompanyNameMatch));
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
        var scanner = new CandidateScanner();
        foreach (var name in new[] { "one", "two", "ONE" })
            scanner.Items.Add(new RegistryValueJunk(@"HKEY_CURRENT_USER\Software\Fixture", name, _first, null)
            {
                DisplayValueName = "Same label"
            });

        var names = JunkManager.FindJunk([_first], [_first], _ => { }, [scanner],
            error => Assert.Fail(error.Message)).Cast<RegistryValueJunk>().Select(value => value.ValueName).ToArray();
        CollectionAssert.AreEqual((string[])["one", "two"], names);
    }
}
