using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Klocman;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Factory.InfoAdders;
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
    private readonly DirectoryInfo _root = CleanupFixture.Create("bcu-junk-path-");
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
    public void DeepPathsVisitOnlyThePrefixUpToTheFirstLink()
    {
        var paths = new List<string>();
        var input = @"C:\Apps\Link\" + string.Concat(Enumerable.Repeat(@"a\", 14000));
        Assert.IsTrue(FileSystemGuard.HasLink(input, path =>
        {
            paths.Add(path);
            return path == @"C:\Apps\Link" ? FileAttributes.ReparsePoint : FileAttributes.Directory;
        }));
        Assert.HasCount(3, paths);
        Assert.AreEqual(@"C:\", paths[0]);
        Assert.AreEqual(@"C:\Apps", paths[1]);
        Assert.AreEqual(@"C:\Apps\Link", paths[2]);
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

        var found = JunkManager.ScanWith([target], new[] { installed, target }, _ => { }, [new SteamFactory(), scanner],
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
    public void ShortcutMustPointInsideTheExclusiveInstallation()
    {
        var folder = _root.CreateSubdirectory("ExampleEditor");
        _first.InstallLocation = folder.FullName;
        var exe = Path.Combine(folder.FullName, "bin", "editor.exe");
        var name = Path.Combine(_root.FullName, "Editor.lnk");
        var shortcut = ShortcutTarget.FromCommand(name, $"\"{exe}\"");
        Assert.IsNotNull(shortcut);
        var scanner = new ShortcutJunk();
        scanner.Add(shortcut);
        scanner.Add(new ShortcutTarget(name + ".lnk", folder.FullName + @"Plus\editor.exe"));
        var item = scanner.FindJunk(_first).Single();
        Assert.AreEqual(name, item.GetDisplayName());
        Assert.IsTrue(new RemovalPolicy([_first], []).Allows(item));

        _second.InstallLocation = _first.InstallLocation;
        Assert.IsFalse(new RemovalPolicy([_first, _second], []).Allows(item));
        _second.InstallLocation = Path.GetDirectoryName(exe);
        Assert.IsFalse(new RemovalPolicy([_second], []).Allows(item));
        _second.InstallLocation = null;
        _second.UninstallerFullFilename = exe;
        Assert.IsFalse(new RemovalPolicy([_second], []).Allows(item));
        _first.InstallLocation = null;
        _first.UninstallerFullFilename = exe;
        Assert.IsEmpty(scanner.FindJunk(_first));
        Assert.IsFalse(new RemovalPolicy([_first], []).Allows(item));
    }

    [TestMethod]
    [DataRow(@"""C:\Apps\Editor\editor.exe"" --app-id=OtherApp")]
    [DataRow(@"""C:\Apps\Editor\user.txt""")]
    [DataRow(@"""C:\Apps\Editor\editor.exe"" ""C:\Work\important.txt""")]
    [DataRow(@"""\\server\share\Editor.exe""")]
    [DataRow(@"""..\editor.exe""")]
    public void SharedLaunchersAndDocumentsAreNotProductShortcuts(string command) =>
        Assert.IsNull(ShortcutTarget.FromCommand(@"C:\Links\Editor.lnk", command));

    [TestMethod]
    public void UninstallerHostAndMatchingCacheNamesAreNotProofOfDirectoryOwnership()
    {
        var host = _root.CreateSubdirectory("CommonTools");
        var installer = Path.Combine(host.FullName, "setup.exe");
        File.WriteAllText(installer, "Fixture");
        _first.UninstallerFullFilename = installer;
        _first.UninstallerKind = UninstallerType.InstallShield;
        _first.BundleProviderKey = Guid.NewGuid();
        var unrelated = Path.Combine(host.FullName, $"data-{_first.BundleProviderKey}.txt");
        File.WriteAllText(unrelated, "User file");

        var scanner = new InstallLocationScanner([_root.FullName]);
        scanner.Setup([_first]);
        Assert.IsEmpty(scanner.FindJunk(_first));
        _first.UninstallerKind = UninstallerType.Msiexec;
        Assert.IsEmpty(scanner.FindJunk(_first));

        _first.InstallLocation = _root.CreateSubdirectory("Editor").FullName;
        Assert.AreEqual(_first.InstallLocation, scanner.FindJunk(_first).Single().GetDisplayName());
    }

    [TestMethod]
    [DataRow(UninstallerType.Nsis)]
    [DataRow(UninstallerType.InnoSetup)]
    public void UninstallerDirectoryMayBeDisplayedButNeverProvesOwnership(UninstallerType type)
    {
        var host = _root.CreateSubdirectory(_first.DisplayName);
        _first.UninstallerKind = type;
        _first.UninstallerFullFilename = Path.Combine(host.FullName, "unins000.exe");
        new InstallLocationGenerator().AddMissingInformation(_first);
        Assert.AreEqual(host.FullName, _first.InstallLocation);
        Assert.IsNull(_first.ConfirmedInstallLocation);

        var scanner = new InstallLocationScanner([]);
        scanner.Setup([_first]);
        Assert.IsEmpty(scanner.FindJunk(_first));
        var policy = new RemovalPolicy([_first], []);
        var samePath = new FileSystemJunk(host, _first, new CommonDriveJunkScanner([_root.FullName]));
        Assert.IsFalse(policy.Allows(samePath));
        _first.InstallLocation = host.FullName;
        Assert.IsTrue(policy.Allows(samePath));
        Assert.ContainsSingle(scanner.FindJunk(_first));
    }

    [TestMethod]
    public void HighScoresStillRequireOwnershipBeforePreselection()
    {
        var score = new ConfidenceCollection();
        score.Add(ConfidenceRecords.ProductNamePerfectMatch);
        score.Add(ConfidenceRecords.CompanyNameMatch);
        score.Add(ConfidenceRecords.AllSubdirsMatched);
        score.Add(new ConfidenceRecord(4, ConfidenceRecords.ExplicitConnection.Reason));
        Assert.IsTrue(score.RawConfidence > 5);
        Assert.AreEqual(ConfidenceLevel.VeryGood, score.Level);
        Assert.IsFalse(score.Recommended);
        Assert.IsFalse(score.HasDirectEvidence);
        score.Add(ConfidenceRecords.ExplicitConnection);
        Assert.IsTrue(score.Recommended);
        Assert.AreEqual(ConfidenceLevel.VeryGood, score.Level);
        score.Add(ConfidenceRecords.UsedBySimilarNamedApp);
        Assert.AreEqual(ConfidenceLevel.VeryGood, score.Level);
        Assert.IsFalse(score.Recommended);
        Assert.IsFalse(score.HasDirectEvidence);
        Assert.AreEqual(new ConfidenceRecord(2).GetHashCode(), new ConfidenceRecord(2).GetHashCode());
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
        Assert.AreEqual(ConfidenceLevel.VeryGood, item.Confidence.Level);
        Assert.IsFalse(item.Confidence.Recommended);
    }

    [TestMethod]
    public void NeitherACustomRootNorItsParentCanBeOfferedByAScanner()
    {
        var programs = _root.CreateSubdirectory("Programs");
        var sibling = _root.CreateSubdirectory("ProgramsPlus");
        var scanner = new CandidateScanner();
        foreach (var directory in new[] { _root, programs, sibling })
            scanner.Items.Add(new FileSystemJunk(directory, _first, null));
        var candidates = JunkManager.ScanWith([_first], [_first], _ => { }, [scanner],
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
        Assert.IsFalse(fuzzy.Confidence.Recommended);

        _root.CreateSubdirectory(_first.DisplayName);
        _second.DisplayName = "exampleeditor Professional";
        scanner.Setup([_first, _second]);
        var shared = scanner.FindJunk(_first).Single(item => item.GetDisplayName().EndsWith(_first.DisplayName, StringComparison.Ordinal));
        Assert.IsFalse(shared.Confidence.Recommended);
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
            JunkManager.ScanWith(inventory, inventory, _ => { }, [scanner], warn));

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
            return scanner.FindJunk(_first).Single().Confidence.ConfidenceParts.Any(record =>
                record == ConfidenceRecords.IsEmptyFolder || record == ConfidenceRecords.AllSubdirsMatched);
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

        var names = JunkManager.ScanWith([_first], [_first], _ => { }, [scanner],
            error => Assert.Fail(error.Message)).Cast<RegistryValueJunk>().Select(value => value.ValueName).ToArray();
        CollectionAssert.AreEqual((string[])["one", "two"], names);
    }
}
