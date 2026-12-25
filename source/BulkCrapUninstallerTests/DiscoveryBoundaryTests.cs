using System;
using System.IO;
using System.Linq;
using Klocman;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Factory.InfoAdders;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class DiscoveryBoundaryTests
{
    [TestMethod]
    public void DefaultDiscoveryDoesNotIndexExecutablesForARegisteredApplication()
    {
        Assert.IsFalse(new ApplicationDiscoveryOptions().ScanDrives);
        var root = Directory.CreateTempSubdirectory();
        try
        {
            for (var i = 0; i < 100; i++) File.WriteAllText(Path.Combine(root.FullName, $"{i}.exe"), "fixture");
            var registered = new ApplicationUninstallerEntry
            {
                DisplayName = "Editor", IsRegistered = true, InstallLocation = root.FullName,
                UninstallString = "vendor.exe /remove"
            };
            new InfoAdderManager(false).AddMissingInformation(registered);
            Assert.IsNull(registered.SortedExecutables);
            Assert.AreEqual(root.FullName, registered.ConfirmedInstallLocation);
            Assert.AreEqual("vendor.exe /remove", registered.UninstallString);
        }
        finally { root.Delete(true); }
    }

    [TestMethod]
    public void OrphanDiscoveryStopsAsSoonAsTheExecutableLimitIsExceeded()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            const int cutoff = DirectoryFactory.MaxOrphanExecutables + 1;
            for (var i = 0; i < cutoff + 10; i++) File.WriteAllText(Path.Combine(root.FullName, $"{i}.exe"), "fixture");
            var budget = new ScanBudget(cutoff);
            var result = DirectoryFactory.ReadProgramDirectory(root, budget);
            Assert.HasCount(cutoff, result.ExecutableFiles);
            Assert.IsFalse(budget.Exhausted);
            Assert.IsEmpty(DirectoryFactory.ScanDirectory(root, []));
        }
        finally { root.Delete(true); }
    }

    [TestMethod]
    public void ASharedDirectoryLimitCountsUnrelatedFilesAndProtectsLaterRoots()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            File.WriteAllText(Path.Combine(root.FullName, "other.txt"), "fixture");
            var budget = new ScanBudget(1);
            Assert.IsEmpty(FileSystemGuard.Directories(root.FullName, budget));
            Assert.Throws<IOException>(() => DirectoryFactory.ReadProgramDirectory(root, budget));
            Assert.IsTrue(budget.Exhausted);
        }
        finally { root.Delete(true); }
    }

    [TestMethod]
    [DataRow("App")]
    [DataRow("bin")]
    [DataRow("Client64")]
    public void AGenericExecutableSubfolderIsNotProofOfOwnershipOfItsParent(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var root = Directory.CreateTempSubdirectory("bcu-shared-");
        try
        {
            var app = root.CreateSubdirectory(name);
            var docs = root.CreateSubdirectory("Documents");
            var exe = Path.Combine(app.FullName, "Editor.exe");
            File.WriteAllText(exe, "fixture");
            File.WriteAllText(Path.Combine(docs.FullName, "Keep.txt"), "user data");
            var found = DirectoryFactory.ScanDirectory(root, []).Single();
            Assert.AreEqual(app.FullName, found.ConfirmedInstallLocation);
            Assert.AreEqual(exe, found.SortedExecutables!.Single());

            var registered = new ApplicationUninstallerEntry { InstallLocation = root.FullName, IsRegistered = true };
            new InfoAdderManager(false).AddMissingInformation(registered);
            Assert.IsNull(registered.SortedExecutables);
            Assert.AreEqual(root.FullName, registered.ConfirmedInstallLocation);
        }
        finally { root.Delete(true); }
    }

    [TestMethod]
    public void AnIgnoredUtilityInBinCannotHideAnIndependentShortNamedSibling()
    {
        var root = Directory.CreateTempSubdirectory("bcu-bin-");
        try
        {
            var bin = root.CreateSubdirectory("bin");
            var app = root.CreateSubdirectory("ABC");
            File.WriteAllText(Path.Combine(bin.FullName, "7z.exe"), "fixture");
            File.WriteAllText(Path.Combine(app.FullName, "Example.exe"), "fixture");
            var found = DirectoryFactory.ScanDirectory(root, []).Single();
            Assert.AreEqual(app.FullName, found.InstallLocation);
            Assert.AreEqual(Path.Combine(app.FullName, "Example.exe"), found.SortedExecutables!.Single());
        }
        finally { root.Delete(true); }
    }

    [TestMethod]
    public void ExcludingAnInstalledDirectoryPreservesSiblingApplicationsAtBothDepths()
    {
        var root = Directory.CreateTempSubdirectory("bcu-inventory-");
        try
        {
            var installed = root.CreateSubdirectory("Foo");
            var child = installed.CreateSubdirectory("Child");
            var sibling = root.CreateSubdirectory("FooBar");
            foreach (var directory in new[] { installed, child, sibling })
                File.WriteAllText(Path.Combine(directory.FullName, "Example.exe"), "fixture");

            string[] exclusions = [installed.FullName];
            Assert.AreEqual(sibling.FullName, DirectoryFactory.ScanDirectory(sibling, exclusions).Single().InstallLocation);
            Assert.AreEqual(sibling.FullName, DirectoryFactory.ScanDirectory(root, exclusions).Single().InstallLocation);
            Assert.HasCount(0, DirectoryFactory.ScanDirectory(child, exclusions));
            Assert.HasCount(0, DirectoryFactory.ScanDirectory(installed, [installed.FullName.ToUpperInvariant().Replace('\\', '/') + "/"]));
            Assert.HasCount(1, DirectoryFactory.ScanDirectory(sibling, ["Foo", "FooBar"]));
        }
        finally { root.Delete(true); }
    }

    [TestMethod]
    public void AProductNamePrefixIsNotAnArchitectureOrBinaryFolder()
    {
        foreach (var name in new[] { "Apple", "Applications", "AppData", "WinMerge", "Windows Terminal",
            "Binary Studio", "WindowsApps", "Client Tools", "Program Files", "X86 Editor" })
            Assert.IsFalse(DirectoryFactory.IsBinaryDirectory(name), name);
        foreach (var name in new[] { "Application", "bin", "Binaries", "Bin-x64", "Win11-ARM64", "client64" })
            Assert.IsTrue(DirectoryFactory.IsBinaryDirectory(name), name);
    }

    [TestMethod]
    public void AlreadyOwnedBinarySubdirectoryIsNotMergedIntoTheParent()
    {
        var root = Directory.CreateTempSubdirectory("bcu-discovery-");
        try
        {
            var registered = root.CreateSubdirectory("bin");
            File.WriteAllText(Path.Combine(registered.FullName, "Executable.exe"), "fixture");
            var sibling = root.CreateSubdirectory("WinMerge");
            File.WriteAllText(Path.Combine(sibling.FullName, "Executable.exe"), "fixture");
            var match = DirectoryFactory.ScanDirectory(root, [registered.FullName]).Single();
            Assert.AreEqual(sibling.FullName, match.InstallLocation);
            Assert.IsTrue(match.IsOrphaned);
            Assert.IsFalse(match.IsRegistered);
            Assert.AreEqual(Path.Combine(sibling.FullName, "Executable.exe"), match.SortedExecutables!.Single());
        }
        finally { root.Delete(true); }
    }

    [TestMethod]
    public void RepeatedRegistryViewsOfOneProductDoNotExpandTheScanRoot()
    {
        var root = Directory.CreateTempSubdirectory("bcu-library-");
        try
        {
            var a = root.CreateSubdirectory("Alpha");
            var b = root.CreateSubdirectory("Beta");
            var first = new ApplicationUninstallerEntry { InstallLocation = a.FullName };
            var duplicate = new ApplicationUninstallerEntry { InstallLocation = a.FullName.ToUpperInvariant() + "\\" };
            var second = new ApplicationUninstallerEntry { InstallLocation = b.FullName };
            Assert.IsEmpty(DirectoryFactory.FindExtraPfDirectories([first, duplicate]));
            Assert.AreEqual(root.FullName, DirectoryFactory.FindExtraPfDirectories([first, duplicate, second]).Single().FullName);
        }
        finally { root.Delete(true); }
    }

    [TestMethod]
    public void MatchingMetadataDoesNotMergeSeparatePortableApplications()
    {
        static ApplicationUninstallerEntry App(string path) => new()
        {
            InstallLocation = path, IsOrphaned = true, IsRegistered = false, DisplayName = "Editor", Publisher = "Example",
            DisplayVersion = "1.0"
        };
        var entries = new System.Collections.Generic.List<ApplicationUninstallerEntry> { App(@"C:\Apps\Editor") };
        ApplicationEntryMerger.MergeResults(entries, [App(@"D:\Apps\Editor")], null);
        Assert.HasCount(2, entries);
        Assert.AreEqual(@"D:\Apps\Editor", entries[1].InstallLocation);
    }
}
