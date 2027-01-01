using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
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
public sealed class CodeExtensionsTests
{
    // A random .bak or .pdf suffix would protect the entire fixture from cleanup review.
    private readonly DirectoryInfo _home = Directory.CreateDirectory(
        Path.Combine(Path.GetTempPath(), "bcu-gallery-" + Guid.NewGuid().ToString("N")));
    private const string Key = "example.tools-1.2.3";
    private const string Registry = """[{"identifier":{"id":"example.tools"},"version":"1.2.3","relativeLocation":"example.tools-1.2.3"}]""";
    private const string Package = """{"name":"tools","publisher":"Example","version":"1.2.3"}""";
    private string Profile => Path.Combine(_home.FullName, "Code");
    private string Installed => Path.Combine(_home.FullName, @".vscode\extensions", Key);
    private string Registration => Path.Combine(_home.FullName, @".vscode\extensions\extensions.json");

    [TestInitialize]
    public void Initialize()
    {
        var packages = Directory.CreateDirectory(Path.Combine(Profile, "CachedExtensionVSIXs"));
        Directory.CreateDirectory(Path.Combine(Installed, "lib"));
        File.WriteAllText(Registration, Registry);
        File.WriteAllText(Path.Combine(Installed, "package.json"),
            """{"version":"1.2.3","publisher":"Example","name":"tools","__metadata":{"size":99,"targetPlatform":"undefined","installedTimestamp":10}}""");
        File.WriteAllText(Path.Combine(Installed, "lib", "index.js"), "shipped");
        File.WriteAllText(Path.Combine(Installed, "readme.md"), "changed");
        File.WriteAllText(Path.Combine(Installed, "scratch.txt"), "notes");
        File.WriteAllText(Path.Combine(Installed, "unsaved.txt"), "protected");
        using var zip = ZipFile.Open(Path.Combine(packages.FullName, Key), ZipArchiveMode.Create);
        Add("extension.vsixmanifest", """
            <PackageManifest xmlns="http://schemas.microsoft.com/developer/vsx-schema/2011">
              <Metadata><Identity Id="tools" Publisher="Example" Version="1.2.3"/></Metadata>
            </PackageManifest>
            """);
        Add("extension/package.json", Package);
        Add("extension/lib/index.js", "shipped");
        Add("extension/readme.md", "shipped");
        Add("extension/unsaved.txt", "protected");

        void Add(string name, string value)
        {
            using var writer = new StreamWriter(zip.CreateEntry(name).Open());
            writer.Write(value);
        }
    }

    [TestCleanup]
    public void Cleanup() => _home.Delete(true);

    private (string Path, byte[] Digest)[] Find() =>
        CodeExtensions.Find(Profile, _home.FullName, ScanBudget.FileTree())
            .Select(file => (file.Path, file.Digest)).ToArray();

    [TestMethod]
    public void AcceptOnlyUnchangedPackageContentsAndRecognizedInstallationMetadata()
    {
        var script = Path.Combine(Installed, "lib", "index.js");
        var manifest = Path.Combine(Installed, "package.json");
        var selected = Find();
        CollectionAssert.AreEquivalent(new[] { script, manifest }, selected.Select(file => file.Path).ToArray());
        foreach (var (path, digest) in selected)
            CollectionAssert.AreEqual(SHA256.HashData(File.ReadAllBytes(path)), digest);
        File.WriteAllText(manifest, Package[..^1] + ""","__metadata":{"notes":"private"}}""");
        Assert.AreEqual(script, Find().Single().Path);
        File.WriteAllText(script, "changed");
        Assert.IsFalse(SHA256.HashData(File.ReadAllBytes(script)).SequenceEqual(selected.Single(f => f.Path == script).Digest));
        Assert.IsEmpty(Find());
    }

    [TestMethod]
    public void PartialManifestEditsOnlyProtectTheManifest()
    {
        var manifest = Path.Combine(Installed, "package.json");
        var script = Path.Combine(Installed, "lib", "index.js");
        foreach (var value in new[] { "{", "[]", Package[..^1] + ""","__metadata":true}""" })
        {
            File.WriteAllText(manifest, value);
            Assert.AreEqual(script, Find().Single().Path);
        }
    }

    [TestMethod]
    public void OtherProfilesAndInvalidRegistrationsPreventSelection()
    {
        var dir = Directory.CreateDirectory(Path.Combine(Profile, @"User\profiles\another"));
        var sibling = Path.Combine(dir.FullName, "extensions.json");
        foreach (var value in new[] { Registry, "{}", "not JSON" })
        {
            File.WriteAllText(sibling, value);
            Assert.IsEmpty(Find());
        }
        File.WriteAllText(sibling, "[]");
        Assert.HasCount(2, Find());
        File.WriteAllText(Registration, Registry.Replace("example.tools-1", @"..\\example.tools-1", StringComparison.Ordinal));
        Assert.IsEmpty(Find());
        File.WriteAllText(Registration, Registry.Replace("1.2.3", "1.2.4", StringComparison.Ordinal));
        Assert.IsEmpty(Find());
    }

    [TestMethod]
    public void RejectMissingArchiveAndDuplicateOrTraversalEntries()
    {
        var path = Path.Combine(Profile, "CachedExtensionVSIXs", Key);
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Update))
            zip.CreateEntry("extension/lib/INDEX.js");
        Assert.IsEmpty(Find());
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Update))
        {
            zip.GetEntry("extension/lib/INDEX.js")!.Delete();
            zip.CreateEntry("extension/../private.txt");
        }
        Assert.IsEmpty(Find());
        File.Delete(path);
        Assert.IsEmpty(Find());
    }

    private sealed class RecordingFile(FileInfo file, ApplicationUninstallerEntry app, IJunkSource source)
        : FileSystemJunk(file, app, source)
    {
        internal int Calls { get; private set; }
        internal override void Delete() => Calls++;
    }

    private (InventorySnapshot Inventory, CleanupReview Review, RecordingFile File) ReviewScript()
    {
        var app = new ApplicationUninstallerEntry
        {
            DisplayName = "Microsoft Visual Studio Code", Publisher = "Microsoft Corporation", IsRegistered = true,
            RegistryPath = $@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Uninstall\BCU-test-{Guid.NewGuid():N}"
        };
        var script = Path.Combine(Installed, "lib", "index.js");
        var source = ProfileFile.Electron(app, "Code", _home.FullName, _home.FullName, ScanBudget.FileTree())
            .Single(item => item.Path.FullName == script);
        var file = new RecordingFile(new FileInfo(script), app, source.Source!);
        file.Confidence.Add(ConfidenceRecords.ExplicitConnection);
        var inventory = new InventorySnapshot([new ApplicationUninstallerEntry { DisplayName = "Other" }], true);
        var review = new CleanupReview(inventory, _ => [file], afterUninstall: true);
        Assert.AreSame(file, review.AutomaticItems.Single());
        return (inventory, review, file);
    }

    [TestMethod]
    [TestCategory("P1Regression")]
    [DataRow("shared")]
    [DataRow("changed")]
    [DataRow("missing")]
    [DataRow("unregistered")]
    [DataRow("invalid")]
    [DataRow("locked")]
    [DataRow("siblingMissing")]
    [DataRow("siblingAdded")]
    public void ChangedExtensionOwnershipInvalidatesAReviewedFile(string change)
    {
        var dir = Directory.CreateDirectory(Path.Combine(Profile, @"User\profiles\other"));
        var sibling = Path.Combine(dir.FullName, "extensions.json");
        File.WriteAllText(sibling, "[]");
        var (inventory, review, file) = ReviewScript();
        var changedFile = change == "locked" ? Registration : null;
        using var held = changedFile == null ? null : File.Open(changedFile, FileMode.Open, FileAccess.Read, FileShare.None);
        switch (change)
        {
            case "shared": File.WriteAllText(sibling, Registry); break;
            case "changed": File.WriteAllText(Registration, Registry + " "); break;
            case "missing": File.Delete(Registration); break;
            case "unregistered": File.WriteAllText(Registration, "[]"); break;
            case "invalid": File.WriteAllText(sibling, "{"); break;
            case "siblingMissing": Directory.Delete(dir.FullName, true); break;
            case "siblingAdded":
                var second = Directory.CreateDirectory(Path.Combine(Profile, @"User\profiles\new"));
                File.WriteAllText(Path.Combine(second.FullName, "extensions.json"), Registry);
                break;
        }
        Assert.IsFalse(review.TryBeginRemoval(inventory, [file], () => Assert.Fail("Invalidation ran for a stale selection.")));
        Assert.AreEqual(0, file.Calls);
        Assert.IsTrue(File.Exists(file.ReviewedPath));
    }

    [TestMethod]
    [TestCategory("P1Regression")]
    [DataRow(true)]
    [DataRow(false)]
    public void ExtensionOwnershipIsRecheckedEvenAfterAdmission(bool shared)
    {
        var (inventory, review, file) = ReviewScript();
        Assert.IsTrue(review.TryBeginRemoval(inventory, [file], () => { }));
        if (shared)
        {
            var dir = Directory.CreateDirectory(Path.Combine(Profile, @"User\profiles\new"));
            File.WriteAllText(Path.Combine(dir.FullName, "extensions.json"), Registry);
            Assert.Throws<IOException>(() => review.Process(file));
        }
        else review.Process(file);
        Assert.AreEqual(shared ? 0 : 1, file.Calls);
        Assert.IsTrue(File.Exists(file.ReviewedPath));
    }
}
