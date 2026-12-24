using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using Klocman;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Junk;
using UninstallTools.Junk.Containers;
using UninstallTools.Uninstaller;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class PackageDiscoveryTests
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("bcu package ");
    private string User => Path.Combine(_root.FullName, "Scoop User");
    private string Global => Path.Combine(_root.FullName, "Scoop Global");

    [TestCleanup]
    public void Cleanup() => _root.Delete(true);

    private static string Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    private string Chocolatey(string name, string? contents = null, bool archive = false)
    {
        Write(Path.Combine(_root.FullName, "choco.exe"), "Not executable");
        var prefix = Path.Combine(_root.CreateSubdirectory(Path.Combine("lib", name)).FullName, name);
        contents ??= $"<package xmlns='urn:fixture'><metadata><id>{name}</id><version>1.0.1</version>" +
            "<title>Product</title><summary>Desc</summary><projectUrl>https://example.org/</projectUrl></metadata></package>";
        if (!archive) return Write(prefix + ".nuspec", contents);
        using var zip = ZipFile.Open(prefix + ".nupkg", ZipArchiveMode.Create);
        using var writer = new StreamWriter(zip.CreateEntry(name + ".nuspec").Open());
        writer.Write(contents);
        return prefix + ".nupkg";
    }

    private List<ApplicationUninstallerEntry> ReadChocolatey(Action<Exception>? report = null) =>
        ChocolateyFactory.Read(_root.FullName, report, default);

    [TestMethod]
    public void MissingManagersOrEmptyCatalogsDoNotRunFallbackCommands()
    {
        Assert.IsEmpty(ReadChocolatey());
        Assert.IsEmpty(ScoopFactory.Read(User, Global, null, default));
        Write(Path.Combine(_root.FullName, "bin", "choco.exe"), "Not executable");
        Write(ScoopFactory.Shim(User), "Not a script");
        Assert.IsEmpty(ReadChocolatey());
        Assert.IsEmpty(ScoopFactory.Read(User, Global, null, default));
    }

    [TestMethod]
    public void ArchiveExpansionLimitAppliesBeforeParsingASmallButHighlyCompressedManifest()
    {
        var data = new string('x', 128 * 1024);
        var path = Chocolatey("dense", $"<package><metadata><id>dense</id><version>1</version>" +
            $"<summary>{data}</summary></metadata></package>", true);
        Assert.IsLessThan(data.Length / 64, new FileInfo(path).Length);
        Assert.Throws<InvalidDataException>(() => ReadChocolatey());
    }

    [TestMethod]
    public void ASecondManifestCannotOverrideTheSelectedPackage()
    {
        var path = Chocolatey("one", archive: true);
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Update))
        using (var writer = new StreamWriter(zip.CreateEntry("ONE.nuspec").Open()))
            writer.Write("<package><metadata><id>one</id><version>2</version></metadata></package>");
        Assert.Throws<InvalidDataException>(() => ReadChocolatey());
    }

    [TestMethod]
    public void OnlyTheTopLevelManifestIsReadAndAnInstalledManifestTakesPriority()
    {
        var archive = Chocolatey("one", archive: true);
        using (var zip = ZipFile.Open(archive, ZipArchiveMode.Update))
        {
            using var nested = zip.CreateEntry("nested/one.nuspec").Open();
            nested.Write("invalid"u8);
        }
        Assert.AreEqual("Product", ReadChocolatey().Single().DisplayName);
        File.WriteAllText(archive, "invalid");
        Chocolatey("one", "<package><metadata><id>one</id><version>3</version><title>Installed</title></metadata></package>");
        Assert.AreEqual("Installed", ReadChocolatey().Single().DisplayName);
    }

    [TestMethod]
    public void OversizedAndDeeplyNestedMetadataCannotHideAHealthyNeighbourOrEnableCleanup()
    {
        Chocolatey("good");
        Chocolatey("huge", new string('x', 1024 * 1024 + 1));
        var open = string.Concat(Enumerable.Repeat("<n>", 32));
        var close = string.Concat(Enumerable.Repeat("</n>", 32));
        Chocolatey("deep", "<package><metadata><id>deep</id><version>1</version>" + open + close + "</metadata></package>");
        var snapshot = InventorySnapshot.Discover(new ApplicationDiscoveryOptions(), _root.FullName, ReadChocolatey);
        Assert.AreEqual("Product", snapshot.Entries.Single().DisplayName);
        Assert.HasCount(2, snapshot.Warnings.OfType<InvalidDataException>().ToList());
        Assert.IsFalse(snapshot.CanClean);
    }

    [TestMethod]
    public void WorkLimitsAreCumulativeAndCannotResetWhenTheNextPackageIsSmall()
    {
        var bytes = new ScanBudget(8, 10);
        bytes.Count(4);
        bytes.Count(6);
        Assert.Throws<IOException>(() => bytes.Count(1));
        Assert.Throws<IOException>(() => bytes.Count());
        var items = new ScanBudget(2);
        items.Count();
        items.Count();
        Assert.Throws<IOException>(() => items.Count());
        Assert.IsTrue(items.Exhausted);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ChocolateyReadsLocalManifestsWithoutExecutingAnything(bool archive)
    {
        Chocolatey("one.install", archive: archive);
        var entry = ReadChocolatey().Single();
        Assert.AreEqual("Choco one.install", entry.RatingId);
        Assert.AreEqual("Product", entry.DisplayName);
        Assert.AreEqual("Desc", entry.Comment);
        Assert.AreEqual("https://example.org/", entry.WebsiteText);
        entry.UninstallString = "choco.exe uninstall all";
        var start = entry.Package!.StartInfo(_root.FullName);
        Assert.AreEqual(Path.Combine(_root.FullName, "choco.exe"), start.FileName);
        Assert.IsFalse(start.UseShellExecute);
        CollectionAssert.AreEqual((string[])["uninstall", "one.install", "-y", "-r"], start.ArgumentList.ToArray());
    }

    [TestMethod]
    public void PartialAndInvalidManifestsCannotEraseHealthyPackagesOrAuthorizeCleanup()
    {
        Chocolatey("first.install");
        Chocolatey("last-tool", "<package><metadata><id>LAST-TOOL</id><title> </title><version>2.0</version></metadata></package>");
        Chocolatey("invalid", "not XML");
        Chocolatey("mismatch", "<package><metadata><id>other</id><version>2</version></metadata></package>");
        Chocolatey("bad", "<!DOCTYPE package [<!ENTITY text 'bad'>]><package><metadata><id>bad</id><version>1</version></metadata></package>");
        var options = new ApplicationDiscoveryOptions { ScanRegistry = true, ScanSteam = false, ScanOculus = false, ScanStoreApps = false };
        var inventory = InventorySnapshot.Discover(options, _root.FullName, ReadChocolatey);
        Assert.HasCount(3, inventory.Warnings);
        CollectionAssert.AreEquivalent((string[])["Product", "last-tool"], inventory.Entries.Select(x => x.DisplayName).ToArray());
        Assert.IsFalse(inventory.CanClean);
    }

    [TestMethod]
    [DataRow("all")]
    [DataRow("ALL")]
    [DataRow("--global")]
    [DataRow("hello;world")]
    [DataRow("two apps")]
    [DataRow("../tool")]
    [DataRow("a|b")]
    public void OnlySinglePackageIdentifiersAreAccepted(string value) =>
        Assert.Throws<InvalidDataException>(() => LocalPackageFactory.RequireId(value));

    [TestMethod]
    [DataRow("record")]
    [DataRow("manager")]
    [DataRow("pending")]
    public void ChangedOrPendingPackagesRequireAFreshReview(string changed)
    {
        var metadata = Chocolatey("one.install");
        var entry = ReadChocolatey().Single();
        if (changed == "pending") Write(Path.Combine(_root.FullName, "lib", "one.install", ".chocolateyPending"), "");
        else File.AppendAllText(changed == "manager" ? ChocolateyFactory.Executable(_root.FullName) : metadata, "changed");
        Assert.Throws<IOException>(() => entry.Package!.StartInfo(_root.FullName));
        if (changed == "pending") Assert.IsEmpty(ReadChocolatey());
    }

    [TestMethod]
    public void SuccessfulExitNeedsEvidenceOfRemovalAndNeverEnablesGenericCleanupForAPackage()
    {
        var record = Chocolatey("one.install");
        var entry = ReadChocolatey().Single();
        var attempt = new BulkUninstallEntry(entry, false, UninstallStatus.Waiting);
        attempt.CompleteAttempt(new(false, true, false, null), 0);
        Assert.AreEqual(UninstallStatus.Unconfirmed, attempt.CurrentStatus);
        var policy = new RemovalPolicy([entry], []);
        Assert.IsFalse(policy.Allows(new FileSystemJunk(new FileInfo(record), entry, null)));
        Directory.Delete(Path.GetDirectoryName(record)!, true);
        var next = new BulkUninstallEntry(entry, false, UninstallStatus.Waiting);
        next.CompleteAttempt(new(false, true, false, null), 0);
        Assert.AreEqual(UninstallStatus.Completed, next.CurrentStatus);
    }

    [TestMethod]
    public void ScoopResolutionFollowsEnvironmentThenPortableThenXdgConfiguration()
    {
        var home = _root.FullName;
        var xdg = Path.Combine(home, ".config");
        Write(Path.Combine(xdg, "scoop", "config.json"),
            """{"ROOT_PATH":"D:/FromSettings","global_path":"D:/Global"}""");
        Assert.AreEqual((@"D:\FromSettings", @"D:\Global"), PackageLocations.Scoop(home, Global, null, null, null));
        Write(Path.Combine(User, "config.json"),
            """{"root_path":"D:/Other","global_path":"D:/FromPortable"}""");
        Assert.AreEqual((User, @"D:\FromPortable"), PackageLocations.Scoop(home, Global, xdg, User, null));
        Assert.AreEqual((User, Global), PackageLocations.Scoop(home, Global, xdg, User, Global));
        Assert.Throws<InvalidDataException>(() => PackageLocations.Scoop(home, Global, xdg, @"C:\", null));
    }

    private string Scoop(string root, string id, string version = "current", string prefix = "")
    {
        var path = Path.Combine(root, "apps", id, version);
        Write(ScoopFactory.Shim(User), "Not executable");
        Write(Path.Combine(path, prefix + "install.json"), """{"architecture":"64bit"}""");
        Write(Path.Combine(path, "app.exe"), "fixture");
        Write(Path.Combine(root, "other.exe"), "fixture");
        Write(Path.Combine(path, prefix + "manifest.json"), """
            {"version":"1.0","homepage":"https://example.org/",
             "architecture":{"64bit":{"bin":[["app.exe","alias"],"../../../other.exe"]}}}
            """);
        return path;
    }

    [TestMethod]
    public void ScoopScopesStayDistinctAndPersistentDataIsNotPurged()
    {
        Scoop(User, "editor");
        Scoop(Global, "editor", "1.0", "scoop-");
        var entries = ScoopFactory.Read(User, Global, null, default);
        Assert.HasCount(2, entries);
        Assert.AreNotEqual(entries[0].GetCacheId(), entries[1].GetCacheId());
        foreach (var entry in entries)
        {
            Assert.IsNotNull(entry.SortedExecutables);
        Assert.AreEqual("app.exe", Path.GetFileName(entry.SortedExecutables.Single()));
            var start = entry.Package!.StartInfo(User, Global);
            var args = new List<string> { "-NoProfile", "-File", ScoopFactory.Shim(User), "uninstall", "editor" };
            if (entry == entries[1]) args.Add("--global");
            CollectionAssert.AreEqual(args, start.ArgumentList.ToArray());
            Assert.Throws<IOException>(() => entry.Package.StartInfo(Global, User));
        }
        var user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var common = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        var guard = new RemovalLocations();
        Assert.IsFalse(guard.Allows(Path.Combine(user, "scoop", "persist", "editor"), true));
        Assert.IsFalse(guard.Allows(Path.Combine(common, "scoop", "apps", "other"), true));
        Assert.IsFalse(guard.Allows(Path.Combine(common, "chocolatey", "bin", "choco.exe"), false));
    }

    [TestMethod]
    public void PackageManagersCannotBeOfferedAsIndividualPackages()
    {
        Chocolatey("Chocolatey");
        Scoop(User, "scoop");
        Assert.IsEmpty(ReadChocolatey());
        Assert.IsEmpty(ScoopFactory.Read(User, Global, null, default));
    }

    [TestMethod]
    public void ScoopChecksActiveVersionAndManifestAgainAtDispatch()
    {
        var version = Scoop(User, "example", "1.0");
        var entry = ScoopFactory.Read(User, Global, null, default).Single();
        File.AppendAllText(Path.Combine(version, "manifest.json"), " ");
        Assert.Throws<IOException>(() => entry.Package!.StartInfo(User, Global));
        var latest = ScoopFactory.Read(User, Global, null, default).Single();
        var next = Directory.CreateDirectory(Path.Combine(User, "apps", "example", "2.0"));
        var newer = Write(Path.Combine(next.FullName, "install.json"), "{}");
        File.SetLastWriteTimeUtc(newer, DateTime.UtcNow.AddHours(1));
        Assert.Throws<IOException>(() => latest.Package!.StartInfo(User, Global));
    }

    [TestMethod]
    public void PackageCommandsCannotBeImportedFromAMatchingFolderOrDisplayString()
    {
        Scoop(User, "example");
        var package = ScoopFactory.Read(User, Global, null, default).Single();
        var other = new ApplicationUninstallerEntry { DisplayName = "example", InstallLocation = package.InstallLocation };
        var inventory = new List<ApplicationUninstallerEntry> { other };
        ApplicationEntryMerger.MergeResults(inventory, [package], null);
        Assert.HasCount(2, inventory);
        Assert.IsNull(other.Package);
        Assert.IsFalse(other.UninstallPossible);
        other.UninstallerKind = UninstallerType.Chocolatey;
        other.UninstallString = "choco uninstall all";
        Assert.Throws<InvalidOperationException>(() => UninstallManager.CreateStartInfo(other, false, _root.FullName));
    }

    [TestMethod]
    public void CancellationIsNotSwallowedByEitherProvider()
    {
        var cancelled = new CancellationToken(true);
        Assert.Throws<OperationCanceledException>(() => ChocolateyFactory.Read(_root.FullName, _ => Assert.Fail(), cancelled));
        Assert.Throws<OperationCanceledException>(() => ScoopFactory.Read(User, Global, _ => Assert.Fail(), cancelled));
    }
}
