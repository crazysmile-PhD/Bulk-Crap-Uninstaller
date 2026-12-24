#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Threading;
using Klocman;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Uninstaller;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BulkCrapUninstallerTests;

[TestClass]
internal sealed class FolderRemovalTests
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("bcu-folder-");

    [TestCleanup]
    public void Cleanup()
    {
        if (Directory.Exists(_root.FullName)) Directory.Delete(_root.FullName, true);
    }

    [TestMethod]
    public void AmbiguousPathsSystemAndApplicationRootsAreRejected()
    {
        foreach (var path in new[] { null, "", ".", "..", "relative", @"C:\", @"\\host\share\App",
                     @"\\?\C:\apps\program", @"C:\user\..\other", @"C:\apps\folder.", @"C:\apps\folder:stream",
                     AppContext.BaseDirectory, Path.GetTempPath(), Environment.SystemDirectory,
                     Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                     Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                     Path.Combine(Environment.SystemDirectory, "deeper") })
            Assert.IsFalse(FolderRemoval.IsCandidate(path), path);
    }

    [TestMethod]
    public void AChangedFileStopsTheWholePlanBeforeAnySiblingIsRemoved()
    {
        var file = Path.Combine(_root.FullName, "first.txt");
        File.WriteAllText(file, "first");
        var sibling = Path.Combine(_root.FullName, "second.txt");
        File.WriteAllText(sibling, "second");
        var plan = FolderRemoval.Review(_root.FullName);
        File.AppendAllText(file, " modified");
        Assert.Throws<IOException>(() => plan.DeleteSelected());
        Assert.IsTrue(File.Exists(sibling));
        Assert.AreEqual("first modified", File.ReadAllText(file));
    }

    [TestMethod]
    public void AReplacementDirectoryIsNeverDeleted()
    {
        var old = _root.CreateSubdirectory("target");
        File.WriteAllText(Path.Combine(old.FullName, "data.txt"), "data");
        var plan = FolderRemoval.Review(old.FullName);
        Directory.Move(old.FullName, Path.Combine(_root.FullName, "before"));
        var replacement = _root.CreateSubdirectory("target");
        Assert.Throws<IOException>(() => plan.DeleteSelected());
        Assert.IsTrue(Directory.Exists(replacement.FullName));
    }

    [TestMethod]
    public void SelectingNothingOrCancellingNeverRemovesFiles()
    {
        var folder = _root.CreateSubdirectory("keep");
        var plan = FolderRemoval.Review(_root.FullName);
        plan.Root.Select(false);
        Assert.AreEqual(1, plan.DeleteSelected());
        Assert.IsTrue(Directory.Exists(folder.FullName));
        Assert.Throws<OperationCanceledException>(() => FolderRemoval.Review(_root.FullName, new CancellationToken(true)));
    }

    [TestMethod]
    public void ExcludedFilesArePreservedAndPartialRemovalIsNotSuccess()
    {
        var folder = _root.CreateSubdirectory("data");
        var keep = Path.Combine(folder.FullName, "personal.txt");
        var remove = Path.Combine(folder.FullName, "remove.txt");
        File.WriteAllText(keep, "keep");
        File.WriteAllText(remove, "delete");
        var plan = FolderRemoval.Review(_root.FullName);
        Assert.AreEqual(10L, plan.Root.Bytes);
        plan.Root.Children.Single().Children.Single(x => x.Info.FullName == keep).Select(false);
        Assert.IsFalse(plan.Root.Selected);
        Assert.AreEqual(FolderRemoval.PartialExitCode, plan.DeleteSelected());
        Assert.IsTrue(File.Exists(keep));
        Assert.IsFalse(File.Exists(remove));
    }

    [TestMethod]
    public void AReviewedNestedFixtureIsRemovedWithoutPolling()
    {
        var child = _root.CreateSubdirectory("資料");
        File.WriteAllText(Path.Combine(child.FullName, "file.txt"), "abc");
        var plan = FolderRemoval.Review(_root.FullName);
        Assert.AreEqual(0, plan.DeleteSelected());
        Assert.IsFalse(Directory.Exists(_root.FullName));
    }

    [TestMethod]
    public void FolderRemovalRequiresExclusiveOwnershipInACompleteSnapshot()
    {
        var app = new ApplicationUninstallerEntry
        {
            InstallLocation = _root.FullName, UninstallerKind = UninstallerType.SimpleDelete
        };
        var other = new ApplicationUninstallerEntry { InstallLocation = _root.FullName };
        Assert.IsTrue(new InventorySnapshot([app], true).CanRemoveFolders([app]));
        Assert.IsFalse(new InventorySnapshot([app], false).CanRemoveFolders([app]));
        Assert.IsFalse(new InventorySnapshot([app, other], true).CanRemoveFolders([app]));
        other.InstallLocation = Path.Combine(_root.FullName, "nested");
        Assert.IsFalse(new InventorySnapshot([other, app], true).CanRemoveFolders([app]));
        Assert.IsFalse(new InventorySnapshot([other], true).CanRemoveFolders([app]));
    }

    [TestMethod]
    public void StaleShellCommandsNeverReplaceAMissingFolderHelper()
    {
        var entry = new ApplicationUninstallerEntry
        {
            InstallLocation = _root.CreateSubdirectory("Product & Tools").FullName,
            UninstallerKind = UninstallerType.SimpleDelete,
            QuietUninstallString = "cmd.exe /c stale"
        };
        Assert.Throws<IOException>(() => UninstallManager.CreateFolderStartInfo(entry, _root.FullName, true));
        var helper = Path.Combine(_root.FullName, FolderRemoval.Executable);
        File.WriteAllText(helper, "placeholder");
        var start = UninstallManager.CreateFolderStartInfo(entry, _root.FullName, true);
        Assert.AreEqual(helper, start.FileName);
        CollectionAssert.AreEqual(new[] { "/Q", entry.InstallLocation }, start.ArgumentList);
        Assert.AreEqual(string.Empty, start.Arguments);
        entry.IsProtected = true;
        Assert.Throws<IOException>(() => UninstallManager.CreateFolderStartInfo(entry, _root.FullName, true));
    }

    // Run separately on a disposable runner with permission to create directory links.
    internal static int VerifyLinkBoundary()
    {
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true" ||
            Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") != "github-hosted") return 2;

        var root = Directory.CreateTempSubdirectory("bcu-link-");
        var target = root.CreateSubdirectory("target");
        var outside = root.CreateSubdirectory("outside");
        var link = Path.Combine(target.FullName, "link");
        var marker = Path.Combine(outside.FullName, "keep.txt");
        try
        {
            File.WriteAllText(marker, "keep");
            File.WriteAllText(Path.Combine(target.FullName, "test.txt"), "test");
            Directory.CreateSymbolicLink(link, outside.FullName);
            Assert.AreEqual(4L, new DirectorySizeCache(default).GetBytes(target.FullName));
            Assert.IsNull(new DirectorySizeCache(default).GetBytes(link));
            Assert.Throws<IOException>(() => FolderRemoval.Review(target.FullName));
            Assert.Throws<IOException>(() => FolderRemoval.Review(link));
            Assert.AreEqual("keep", File.ReadAllText(marker));
            return 0;
        }
        finally
        {
            if (Directory.Exists(link)) Directory.Delete(link);
            root.Delete(true);
        }
    }
}
