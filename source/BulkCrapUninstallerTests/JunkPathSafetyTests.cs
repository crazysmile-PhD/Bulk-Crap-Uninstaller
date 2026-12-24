using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Junk;
using UninstallTools.Junk.Containers;
using UninstallTools.Junk.Finders.Misc;
using UninstallTools.Junk.Finders.Registry;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class JunkPathSafetyTests
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("bcu-junk-path-");

    [TestCleanup]
    public void Cleanup() => _root.Delete(true);

    [TestMethod]
    public void ReparseAncestorsAreRejectedBeforeInspectingTheirChildren()
    {
        Assert.IsTrue(JunkPath.HasLink(@"C:\Junction\Child", path => path switch
        {
            @"C:\" => FileAttributes.Directory,
            @"C:\Junction" => FileAttributes.Directory | FileAttributes.ReparsePoint,
            _ => throw new AssertFailedException("Followed a junction")
        }));
        Assert.AreEqual(FileAttributes.ReparsePoint, JunkPath.ScanOptions(SearchOption.AllDirectories).AttributesToSkip);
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
        foreach (FileSystemInfo path in new FileSystemInfo[] { host, game, shared, file })
            target.AdditionalJunk.Add(new FileSystemJunk(path, target, null));

        var found = JunkManager.FindJunk([target], new[] { installed, target }, _ => { }, new[] { new SteamFactory() },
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
}
