#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using Klocman;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Junk;
using UninstallTools.Junk.Confidence;
using UninstallTools.Junk.Containers;
using UninstallTools.Junk.Finders.Drive;

namespace BulkCrapUninstallerTests;

[TestClass]
[TestCategory("P3Regression")]
[TestCategory("BCU-67")]
public sealed class CacheEvidenceTests
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("bcu-cache-evidence-");
    private readonly InventorySnapshot _inventory = new([new ApplicationUninstallerEntry { DisplayName = "Other" }], true);
    private readonly ApplicationUninstallerEntry _app = new()
    {
        DisplayName = "Audacity", Publisher = "Example", IsRegistered = true, RegistryPath = new ReinstalledProduct().FullName
    };

    [TestCleanup]
    public void Cleanup() => _root.Delete(true);

    private sealed class Observed(FileSystemJunk original) : FileSystemJunk(original.Path, original.Application, original.Source)
    {
        internal int Calls { get; private set; }
        internal Action<string>? OnDelete { get; set; }
        internal override void Delete()
        {
            Calls++;
            OnDelete?.Invoke(ReviewedPath);
        }
    }

    private IReadOnlyList<FileSystemJunk> Scan() =>
        VerifiedCache.Find(_app, _app.DisplayName, _root.FullName, true, ScanBudget.FileTree());

    private CleanupReview Review(params Observed[] files)
    {
        foreach (var file in files) file.Confidence.Add(ConfidenceRecords.ExplicitConnection);
        var review = new CleanupReview(_inventory, _ => files, afterUninstall: true);
        Assert.HasCount(files.Length, review.AutomaticItems);
        return review;
    }

    private (Observed Target, string Evidence) Prepare(string type)
    {
        string proof;
        if (type == "thumbnail")
        {
            _app.DisplayName = "SumatraPDF";
            var pdf = _root.CreateSubdirectory(_app.DisplayName);
            proof = Path.Combine(pdf.FullName, "SumatraPDF-settings.txt");
            File.WriteAllText(proof, "fixture");
            var image = Path.Combine(pdf.CreateSubdirectory("sumatrapdfcache").FullName, new string('a', 32) + ".png");
            File.WriteAllBytes(image, [137, 80, 78, 71, 13, 10, 26, 10]);
        }
        else
        {
            var profile = _root.CreateSubdirectory(_app.DisplayName);
            File.WriteAllText(Path.Combine(profile.FullName, "audacity.cfg"), "config");
            File.WriteAllText(Path.Combine(profile.FullName, "pluginregistry.cfg"), "plugins");
            File.WriteAllText(Path.Combine(profile.FullName, "lastlog.txt"), "Audacity");
            proof = Path.Combine(profile.FullName, type);
        }
        return (new Observed(Scan().Single()), proof);
    }

    [TestMethod]
    [DataRow("audacity.cfg", false)]
    [DataRow("pluginregistry.cfg", false)]
    [DataRow("thumbnail", false)]
    [DataRow("audacity.cfg", true)]
    [DataRow("pluginregistry.cfg", true)]
    [DataRow("thumbnail", true)]
    public void LostOrReplacedEvidenceInvalidatesAnOpenReview(string role, bool replace)
    {
        var (target, proof) = Prepare(role);
        var review = Review(target);
        File.Move(proof, proof + ".old");
        if (replace) File.WriteAllText(proof, "replacement");
        else Assert.IsEmpty(Scan());
        Assert.IsFalse(((VerifiedCache)target.Source!).Describes(target));
        Assert.IsFalse(review.TryBeginRemoval(_inventory, [target], () => Assert.Fail()));
        Assert.AreEqual(0, target.Calls);
        Assert.IsTrue(File.Exists(target.ReviewedPath));
    }

    [TestMethod]
    [DataRow("unchanged")]
    [DataRow("proof")]
    [DataRow("target")]
    [DataRow("same size and time")]
    public void EvidenceIsRecheckedAfterConfirmationAndBeforeTheAction(string change)
    {
        var (target, proof) = Prepare("audacity.cfg");
        var review = Review(target);
        Assert.IsTrue(review.TryBeginRemoval(_inventory, [target], () => { }));
        if (change == "proof") File.Delete(proof);
        if (change == "target") File.AppendAllText(target.ReviewedPath, " changed");
        if (change == "same size and time")
        {
            var stamp = File.GetLastWriteTimeUtc(target.ReviewedPath);
            File.WriteAllText(target.ReviewedPath, "Personal");
            File.SetLastWriteTimeUtc(target.ReviewedPath, stamp);
        }
        if (change == "unchanged") review.Process(target);
        else Assert.Throws<IOException>(() => review.Process(target));
        Assert.AreEqual(change == "unchanged" ? 1 : 0, target.Calls);
        Assert.IsTrue(File.Exists(target.ReviewedPath));
    }

    private (Observed Index, Observed Data, Observed Resource) Blocks()
    {
        var cache = _root.CreateSubdirectory(Path.Combine(_app.DisplayName, "GPUCache"));
        File.WriteAllBytes(Path.Combine(cache.FullName, "index"), [0xc3, 0xca, 0x03, 0xc1]);
        File.WriteAllBytes(Path.Combine(cache.FullName, "data_0"), [0xc3, 0xca, 0x04, 0xc1]);
        File.WriteAllText(Path.Combine(cache.FullName, "f_0000ff"), "cache");
        var files = Scan().ToDictionary(f => f.Path.Name, f => new Observed(f));
        return (files["index"], files["data_0"], files["f_0000ff"]);
    }

    [TestMethod]
    [DataRow("external")]
    [DataRow("failed")]
    [DataRow("same review")]
    [DataRow("recreated")]
    [DataRow("other review")]
    [DataRow("changed header")]
    public void OnlySuccessfulRemovalByThisReviewCanAccountForMissingCacheEvidence(string mode)
    {
        var (index, data, resource) = Blocks();
        var review = Review(index, data, resource);
        Assert.IsTrue(review.TryBeginRemoval(_inventory, [index, data, resource], () => { }));
        index.OnDelete = File.Delete;
        if (mode == "other review")
        {
            var otherIndex = new Observed(index) { OnDelete = File.Delete };
            var other = Review(otherIndex);
            Assert.IsTrue(other.TryBeginRemoval(_inventory, [otherIndex], () => { }));
            other.Process(otherIndex);
        }
        else if (mode == "external") File.Delete(index.ReviewedPath);
        else if (mode == "changed header")
        {
            var time = File.GetLastWriteTimeUtc(data.ReviewedPath);
            File.WriteAllBytes(data.ReviewedPath, [1, 2, 3, 4]);
            File.SetLastWriteTimeUtc(data.ReviewedPath, time);
        }
        else if (mode == "failed")
        {
            index.OnDelete = path => { File.Delete(path); throw new IOException("simulated failure"); };
            Assert.Throws<IOException>(() => review.Process(index));
        }
        else
        {
            review.Process(index);
            if (mode == "recreated") File.WriteAllBytes(index.ReviewedPath, [0xc3, 0xca, 0x03, 0xc1]);
        }
        if (mode == "same review")
        {
            data.OnDelete = File.Delete;
            review.Process(data);
            review.Process(resource);
        }
        else Assert.Throws<IOException>(() => review.Process(resource));
        Assert.AreEqual(mode == "same review" ? 1 : 0, resource.Calls);
        Assert.IsTrue(File.Exists(resource.ReviewedPath));
    }

    [TestMethod]
    [DataRow("manifest")]
    [DataRow("download")]
    [DataRow("block map")]
    [DataRow("own batch")]
    public void AnUpdaterCompanionCannotOutliveItsProofOutsideTheCurrentCleanup(string mode)
    {
        var fixture = Path.Combine(AppContext.BaseDirectory, "BCUninstaller.exe");
        var info = FileVersionInfo.GetVersionInfo(fixture);
        _app.DisplayName = info.ProductName!;
        _app.Publisher = info.CompanyName!;
        var directory = _root.CreateSubdirectory(_app.DisplayName + "-updater");
        var package = Path.Combine(directory.FullName, "installer.exe");
        File.Copy(fixture, package);
        var map = Path.Combine(directory.FullName, "current.blockmap");
        var size = new FileInfo(package).Length;
        using (var gzip = new GZipStream(File.Create(map), CompressionLevel.Fastest))
            JsonSerializer.Serialize(gzip, new
            {
                version = "2",
                files = new[] { new { name = "file", offset = 0, sizes = new[] { size },
                    checksums = new[] { Convert.ToBase64String(new byte[18]) } } }
            });
        var pending = directory.CreateSubdirectory("pending");
        var download = Path.Combine(pending.FullName, "update-1.0.exe");
        File.Copy(fixture, download);
        var manifest = Path.Combine(pending.FullName, "update-info.json");
        var digest = Convert.ToBase64String(SHA512.HashData(File.ReadAllBytes(download)));
        File.WriteAllText(manifest, JsonSerializer.Serialize(new { fileName = Path.GetFileName(download), sha512 = digest }));

        var files = Scan().ToDictionary(f => f.ReviewedPath, f => new Observed(f));
        var review = Review(files.Values.ToArray());
        Assert.HasCount(4, files);
        Assert.IsTrue(review.TryBeginRemoval(_inventory, review.AutomaticItems, () => { }));
        if (mode == "own batch")
        {
            foreach (var path in new[] { package, manifest, download, map })
            {
                files[path].OnDelete = File.Delete;
                review.Process(files[path]);
            }
            Assert.AreEqual(4, review.RemovedCount);
        }
        else
        {
            var (lost, item) = mode switch
            {
                "manifest" => (manifest, download),
                "download" => (download, manifest),
                _ => (package, map)
            };
            File.Delete(lost);
            Assert.Throws<IOException>(() => review.Process(files[item]));
            Assert.AreEqual(0, files[item].Calls);
        }
    }
}
