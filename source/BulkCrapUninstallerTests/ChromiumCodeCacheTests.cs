using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Klocman;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Junk;
using UninstallTools.Junk.Finders.Drive;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class ChromiumCodeCacheTests
{
    private readonly DirectoryInfo _profile = CleanupFixture.Create("bcu-simple-");

    [TestCleanup]
    public void Cleanup() => _profile.Delete(true);

    private string Entry(string directory, bool paired = true)
    {
        var folder = _profile.CreateSubdirectory(directory);
        var path = Path.Combine(folder.FullName, paired ? "01ab7e6bb2205d9d_0" : "01ab7e6bb2205d9d_1");
        var key = "https://example.invalid/cache.js"u8;
        using var writer = new BinaryWriter(File.Create(path));
        writer.Write(0xfcfb6d1ba7725c30UL);
        writer.Write(5);
        writer.Write(key.Length);
        writer.Write(0L);
        writer.Write(key);
        writer.Write("payload"u8);
        writer.Write(0xf4fa6f45970d41d8UL);
        writer.Write(0L);
        writer.Write(0L);
        if (paired)
        {
            writer.Write("data"u8);
            writer.Write(SHA256.HashData(key));
            writer.Write(0xf4fa6f45970d41d8UL);
            writer.Write(2);
            writer.Write(0);
            writer.Write(4);
            writer.Write(0);
        }
        return path;
    }

    private string[] Find() => ChromiumCodeCache.Find(_profile.FullName, ScanBudget.FileTree()).ToArray();

    [TestMethod]
    public void SelectOnlyIndividualCommittedEntriesInTheTwoExpectedFolders()
    {
        var js = Entry(@"Code Cache\js");
        var wasm = Entry(@"Code Cache\wasm", false);
        Entry(@"Code Cache\js\deeper");
        Entry(@"Code Cache\other");
        Entry(@"Code Cache\js\index-dir");
        var dir = Path.GetDirectoryName(js)!;
        File.Copy(js, Path.Combine(dir, "index"));
        File.Copy(js, Path.Combine(dir, "personal.txt"));
        File.Copy(js, Path.Combine(dir, "0000000000000000_0"));
        File.Copy(js, Path.Combine(dir, "01ab7e6bb2205d9d_s"));
        CollectionAssert.AreEquivalent(new[] { js, wasm }, Find());
    }

    [TestMethod]
    [TestCategory("RefactorRegression")]
    [TestCategory("BCU-87")]
    public void MixedCaseFoldersUseTheSameRecordValidationAsIndividualFiles()
    {
        var path = Entry(@"FixturePaint\cOdE CaChe\Js");
        var app = new ApplicationUninstallerEntry
        {
            DisplayName = "FixturePaint", IsRegistered = true, RegistryPath = new ReinstalledProduct().FullName
        };
        var source = new ApplicationDataHints([app], [_profile.FullName]);
        var snapshot = new InventorySnapshot([new ApplicationUninstallerEntry { DisplayName = "Other" }], true);
        CleanupReview Review() => new(snapshot, report => JunkManager.ScanWith(
            [app], snapshot.Entries.ToList(), _ => { }, [source], report), afterUninstall: true);
        string[] FindFiles() => ChromiumCodeCache.Find(Path.Combine(_profile.FullName, app.DisplayName),
            ScanBudget.FileTree()).ToArray();
        var pending = Review();
        Assert.HasCount(2, pending.Candidates);
        Assert.AreEqual(path, FindFiles().Single(), true);

        var timestamp = File.GetLastWriteTimeUtc(path);
        var bytes = File.ReadAllBytes(path);
        bytes[0] ^= 0xff;
        File.WriteAllBytes(path, bytes);
        File.SetLastWriteTimeUtc(path, timestamp);
        Assert.IsFalse(pending.TryBeginRemoval(snapshot, pending.Candidates, () => Assert.Fail()));
        var fresh = Review();
        Assert.HasCount(2, fresh.Candidates);
        Assert.IsEmpty(CleanupSelection.Recommended(fresh.Candidates));
        Assert.IsEmpty(fresh.AutomaticItems);
        Assert.IsEmpty(FindFiles());
    }

    [TestMethod]
    [TestCategory("BCU-102")]
    [DataRow(true, "01AB7E6BB2205D9D_0")]
    [DataRow(false, "01Ab7e6bB2205D9D_1")]
    public void HexCaseAffectsNeitherRecognitionNorVerification(bool paired, string name)
    {
        var path = Entry(@"Code Cache\js", paired);
        var renamed = Path.Combine(Path.GetDirectoryName(path)!, name);
        File.Move(path, path + ".tmp");
        File.Move(path + ".tmp", renamed);
        Assert.AreEqual(renamed, Find().Single());
        File.WriteAllText(renamed, "unknown");
        Assert.IsTrue(ChromiumCodeCache.IsRecord(new FileInfo(renamed)));
        Assert.IsEmpty(Find());
    }

    [TestMethod]
    public void RejectBadHeaderKeyFlagsAndBothFooters()
    {
        var path = Entry(@"Code Cache\js");
        var bytes = File.ReadAllBytes(path);
        foreach (var position in new[] { 0, 8, 12, 24, bytes.Length - 84, bytes.Length - 56,
                     bytes.Length - 24, bytes.Length - 16, bytes.Length - 8 })
        {
            bytes[position] ^= 0xff;
            File.WriteAllBytes(path, bytes);
            Assert.IsEmpty(Find());
            bytes[position] ^= 0xff;
        }
        File.WriteAllBytes(path, bytes[..40]);
        Assert.IsEmpty(Find());
    }

    [TestMethod]
    public void EditorRequiresTheVersionedCacheLayout()
    {
        var chrome = Path.Combine("CachedData", new string('a', 40), "chrome");
        var path = Entry(Path.Combine(chrome, "js"));
        Entry(@"CachedData\personal\chrome\js");
        Assert.IsEmpty(Find());
        Assert.AreEqual(path, ChromiumCodeCache.FindEditorCache(
            Path.Combine(_profile.FullName, chrome), ScanBudget.FileTree()).Single());
        Assert.IsEmpty(ChromiumCodeCache.FindEditorCache(
            Path.Combine(_profile.FullName, @"CachedData\personal\chrome"), ScanBudget.FileTree()));
    }

    [TestMethod]
    public void BudgetCannotExposePartialResults()
    {
        Entry(@"Code Cache\js");
        Entry(@"Code Cache\wasm");
        Assert.Throws<IOException>(() => ChromiumCodeCache.Find(_profile.FullName, new ScanBudget(2)).ToArray());
    }

    [TestMethod]
    public void IgnoreProfilesInsideRecoveryFolders()
    {
        Entry(@"Backups\App\Code Cache\js");
        Assert.IsEmpty(ChromiumCodeCache.Find(Path.Combine(_profile.FullName, @"Backups\App"), ScanBudget.FileTree()));
    }
}
