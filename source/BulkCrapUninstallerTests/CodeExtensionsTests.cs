using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using Klocman;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools.Junk.Finders.Drive;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class CodeExtensionsTests
{
    private readonly DirectoryInfo _home = Directory.CreateTempSubdirectory("bcu-gallery-");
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
        CodeExtensions.Find(Profile, _home.FullName, ScanBudget.FileTree()).ToArray();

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
}
