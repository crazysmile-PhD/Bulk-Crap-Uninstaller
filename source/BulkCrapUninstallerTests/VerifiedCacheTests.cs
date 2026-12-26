using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Junk;
using UninstallTools.Junk.Containers;
using UninstallTools.Junk.Finders.Drive;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class VerifiedCacheTests
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("bcu-verified-");
    private readonly ReinstalledProduct _registration = new();
    private readonly ApplicationUninstallerEntry _app = new() { DisplayName = "ExampleEditor", Publisher = "Northwind" };
    private readonly ApplicationUninstallerEntry _other = new() { DisplayName = "Other Player" };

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

    private CleanupReview Review(bool local = true, bool after = true, bool warning = false)
    {
        var inventory = new InventorySnapshot([_other], true);
        var scanner = new ApplicationDataHints([_app], [_root.FullName]) { LocalRoot = local ? _root.FullName : "" };
        return new CleanupReview(inventory, report =>
        {
            if (warning) report(new IOException("Incomplete inventory"));
            return JunkManager.ScanWith([_app], [_other], _ => { }, [scanner], report);
        }, afterUninstall: after);
    }

    private string MakeInstaller()
    {
        var exe = Path.Combine(AppContext.BaseDirectory, "BCUninstaller.exe");
        var info = FileVersionInfo.GetVersionInfo(exe);
        _app.DisplayName = info.ProductName;
        _app.Publisher = info.CompanyName;
        var folder = _root.CreateSubdirectory(_app.DisplayName + "-updater");
        var path = Path.Combine(folder.FullName, "installer.exe");
        File.Copy(exe, path);
        File.WriteAllText(Path.Combine(folder.FullName, "draft.md"), "keep");
        return path;
    }

    [TestMethod]
    public void PendingDownloadRequiresConsistentManifestProductAndHash()
    {
        var installer = MakeInstaller();
        var pending = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(installer)!, "pending"));
        var staged = Path.Combine(pending.FullName, "update-1.2.3.exe");
        File.Copy(installer, staged);
        var hash = Convert.ToBase64String(SHA512.HashData(File.ReadAllBytes(staged)));
        var info = Path.Combine(pending.FullName, "update-info.json");
        var name = Path.GetFileName(staged);
        var valid = JsonSerializer.Serialize(new { fileName = name, sha512 = hash, isAdminRightsRequired = false });
        foreach (var invalid in new[]
                 {
                     "not JSON", "{}", JsonSerializer.Serialize(new { fileName = name, sha512 = new string('x', 88) }),
                     JsonSerializer.Serialize(new { fileName = @"..\installer.exe", sha512 = hash }),
                     JsonSerializer.Serialize(new { fileName = name, sha512 = hash, notes = "personal" })
                 })
        {
            File.WriteAllText(info, invalid);
            Assert.AreEqual(installer, Review().AutomaticItems.Single().GetDisplayName());
        }
        File.WriteAllText(info, valid);
        File.WriteAllText(Path.Combine(pending.FullName, "readme.md"), "kept");
        var inventory = new InventorySnapshot([_other], true);
        var review = new CleanupReview(inventory, _ => Review().Candidates, afterUninstall: true);
        CollectionAssert.AreEquivalent(new[] { installer, staged, info },
            review.AutomaticItems.Select(x => x.GetDisplayName()).ToArray());
        Assert.IsTrue(review.TryBeginRemoval(inventory, review.AutomaticItems, () => { }));
        var time = File.GetLastWriteTimeUtc(info);
        File.WriteAllText(info, valid.Replace("1.2.3", "2.2.3", StringComparison.Ordinal));
        File.SetLastWriteTimeUtc(info, time);
        Assert.Throws<IOException>(() => review.Process(review.Actions.Single(x => x.GetDisplayName() == info)));
        File.WriteAllText(info, valid);
        _app.Publisher = "Unrelated";
        Assert.IsEmpty(Review().AutomaticItems);
    }

    [TestMethod]
    public void OnlyMapMatchingTheVerifiedInstallerLengthQualifies()
    {
        var exe = MakeInstaller();
        var map = Path.Combine(Path.GetDirectoryName(exe)!, "current.blockmap");
        File.WriteAllText(map, "keep my notes");
        Assert.AreEqual(exe, Review().AutomaticItems.Single().GetDisplayName());
        var length = new FileInfo(exe).Length;
        foreach (var size in new[] { length + 1, length })
        {
            using (var gzip = new GZipStream(File.Create(map), CompressionLevel.Fastest))
                JsonSerializer.Serialize(gzip, new
                {
                    version = "2",
                    files = new[] { new { name = "file", offset = 0, sizes = new[] { size },
                        checksums = new[] { Convert.ToBase64String(new byte[18]) } } }
                });
            Assert.HasCount(size == length ? 2 : 1, Review().AutomaticItems);
        }
    }

    [TestMethod]
    public void OnlyVerifiedInstallerFilesUnderExclusiveLocalUpdaterAreAutomatic()
    {
        var path = MakeInstaller();
        var review = Review();
        Assert.AreEqual(path, review.AutomaticItems.Single().GetDisplayName());
        Assert.IsEmpty(Review(local: false).AutomaticItems);
        Assert.IsEmpty(Review(after: false).AutomaticItems);
        Assert.IsEmpty(Review(warning: true).AutomaticItems);
        _other.DisplayName = _app.DisplayName + " Companion";
        Assert.IsEmpty(Review().AutomaticItems);
        _other.DisplayName = "Other Player";
        _app.Publisher = "Different Company";
        Assert.IsEmpty(Review().AutomaticItems);
    }

    [TestMethod]
    public void PackageIdCanIdentifyOnlyTheMatchingInstallerAndNeverAnotherProfile()
    {
        var installer = MakeInstaller();
        var stem = Path.GetFileNameWithoutExtension("BCUninstaller.exe");
        var id = "@" + stem + "-desktop";
        var folder = _root.CreateSubdirectory(id + "-updater");
        var package = Path.Combine(folder.FullName, "installer.exe");
        File.Move(installer, package);
        File.WriteAllText(Path.Combine(folder.FullName, "setup.exe"), "not an installer");
        var profile = _root.CreateSubdirectory(id + @"\GPUCache");
        File.WriteAllBytes(Path.Combine(profile.FullName, "index"), [0xc3, 0xca, 0x03, 0xc1]);
        File.WriteAllBytes(Path.Combine(profile.FullName, "data_0"), [0xc3, 0xca, 0x04, 0xc1]);
        Assert.IsEmpty(Review().AutomaticItems);
        _app.CapturedRegistryExecutable = Path.Combine(AppContext.BaseDirectory, "BCUninstaller.exe");
        Assert.AreEqual(package, Review().AutomaticItems.Single().GetDisplayName());
        Assert.IsEmpty(Review(local: false).AutomaticItems);
        _other.DisplayName = id;
        Assert.IsEmpty(Review().AutomaticItems);
        _other.DisplayName = "Other Player";
        _app.Publisher = "Unrelated publisher";
        Assert.IsEmpty(Review().AutomaticItems);
    }

    [TestMethod]
    public void ReinstallationInvalidatesAnAlreadyScannedCache()
    {
        var path = MakeInstaller();
        var inventory = new InventorySnapshot([_other], true);
        var review = new CleanupReview(inventory, _ => Review().Candidates, afterUninstall: true);
        Assert.IsTrue(review.TryBeginRemoval(inventory, review.AutomaticItems, () => { }));
        _registration.Register();
        Assert.Throws<IOException>(() => review.Process(review.Actions.Single()));
        Assert.IsTrue(File.Exists(path));
    }

    [TestMethod]
    public void LeaveUnknownAndRecoveryFilesInRealCacheLayout()
    {
        var cache = _root.CreateSubdirectory(@"ExampleEditor\Cache\Cache_Data");
        var index = Path.Combine(cache.FullName, "index");
        var data = Path.Combine(cache.FullName, "data_0");
        var resource = Path.Combine(cache.FullName, "f_0000ff");
        File.WriteAllBytes(index, [0xc3, 0xca, 0x03, 0xc1]);
        File.WriteAllText(data, "invalid");
        File.WriteAllText(resource, "cached");
        File.WriteAllText(Path.Combine(cache.FullName, "draft.aup3unsaved-wal"), "protected");
        File.WriteAllText(Path.Combine(cache.FullName, "notes.md"), "keep");
        Assert.IsEmpty(Review().AutomaticItems);
        File.WriteAllBytes(data, [0xc3, 0xca, 0x04, 0xc1]);
        var result = Review();
        CollectionAssert.AreEquivalent(new[] { index, data, resource },
            result.AutomaticItems.Select(item => item.GetDisplayName()).ToArray());
        Assert.IsTrue(result.Candidates.All(item => item is FileSystemJunk { Path: FileInfo }));
        _app.IsProtected = true;
        Assert.IsEmpty(Review().AutomaticItems);
    }

    [TestMethod]
    public void UnexpectedArchivesAndAnExactFolderNameAreNotProof()
    {
        var profile = _root.CreateSubdirectory(_app.DisplayName);
        File.WriteAllText(Path.Combine(profile.FullName, "ExampleEditor-1.2.3.asar"), "not an archive");
        File.WriteAllText(Path.Combine(profile.FullName, "preferences.json"), "{}");
        File.WriteAllText(Path.Combine(profile.FullName, "installer.exe"), "MZ");
        var result = Review();
        Assert.IsEmpty(result.AutomaticItems);
        Assert.AreEqual(profile.FullName, result.Candidates.Single().GetDisplayName());
    }
}
