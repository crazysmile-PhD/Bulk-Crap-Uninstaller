using System.IO;
using System.IO.Compression;
using System.Linq;
using Klocman;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools.Junk.Finders.Drive;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class CodeCacheFilesTests
{
    private readonly DirectoryInfo _profile = Directory.CreateTempSubdirectory("bcu-code-");
    private const string Id = "example.language-tools-1.2.3";
    private const string Package = """{"name":"language-tools","publisher":"Example","version":"1.2.3"}""";

    [TestCleanup]
    public void Cleanup() => _profile.Delete(true);

    private string CreatePackage(string filename, string? platform = null, string? json = Package,
        string prefix = "", bool duplicate = false)
    {
        var directory = _profile.CreateSubdirectory("CachedExtensionVSIXs");
        var path = Path.Combine(directory.FullName, filename);
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        var target = platform == null ? "" : $" TargetPlatform=\"{platform}\"";
        Write("extension.vsixmanifest", prefix + $"""
            <PackageManifest Version="2.0.0" xmlns="http://schemas.microsoft.com/developer/vsx-schema/2011">
              <Metadata><Identity Id="language-tools" Publisher="Example" Version="1.2.3"{target}/></Metadata>
            </PackageManifest>
            """);
        if (json != null) Write("extension/package.json", json);
        if (duplicate) Write("extension/package.json", Package);
        return path;

        void Write(string name, string text)
        {
            using var writer = new StreamWriter(archive.CreateEntry(name).Open());
            writer.Write(text);
        }
    }

    private string[] Find() => CodeCacheFiles.Find(_profile.FullName, ScanBudget.FileTree()).ToArray();

    [TestMethod]
    public void RejectsModifiedComputerUsePluginIncludingItsCompletionFlag()
    {
        var folder = _profile.CreateSubdirectory(@"agent-host\computer-use-plugin\0.1.102\win32-x64");
        // Matching names and lengths alone must not cause even .complete to be removed.
        MakeFile(".complete", 0);
        MakeFile("computer-use-mcp.exe", 4039968);
        MakeFile("CopilotComputerUse.exe", 3925280);
        MakeFile("mcp.json", 240);
        MakeFile("plugin.json", 186);
        Assert.IsEmpty(Find());
        MakeFile("user-notes.txt", 16);
        Assert.IsEmpty(Find());

        void MakeFile(string name, int size)
        {
            using var stream = File.Create(Path.Combine(folder.FullName, name));
            stream.SetLength(size);
        }
    }

    [TestMethod]
    public void RecognizesOnlyMatchingGalleryPackages()
    {
        var portable = CreatePackage(Id);
        var windows = CreatePackage(Id + "-win32-x64", "win32-x64");
        CreatePackage(Id + ".vsix");
        CreatePackage(Id + ".sigzip");
        CreatePackage(Id + "-win32-arm64", "win32-x64");
        CreatePackage("other.language-tools-1.2.3");
        CreatePackage("example.language-tools-1.2.4");
        CreatePackage("example.different-1.2.3");
        var outside = _profile.CreateSubdirectory("extensions");
        File.Copy(portable, Path.Combine(outside.FullName, Id));
        var results = Find();
        Assert.HasCount(2, results);
        Assert.Contains(portable, results);
        Assert.Contains(windows, results);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("{}")]
    [DataRow("malformed")]
    [DataRow("""{"name":"language-tools","publisher":"Other","version":"1.2.3"}""")]
    [DataRow("""{"name":"language-tools","publisher":"Example","version":"1.2.4"}""")]
    [DataRow("""{"name":"language-tools","publisher":"Example","version":"1.2.3","version":"1.2.3"}""")]
    public void RejectsMissingInvalidOrMismatchedJson(string? json)
    {
        CreatePackage(Id, json: json);
        Assert.IsEmpty(Find());
    }

    [TestMethod]
    public void RejectsAmbiguousUnboundedAndMalformedArchives()
    {
        var path = CreatePackage(Id, duplicate: true);
        CreatePackage(Id + "-win32-x64", "win32-x64", prefix: "<!DOCTYPE PackageManifest>");
        CreatePackage(Id + "-win32-arm64", "win32-arm64", new string(' ', 512 * 1024) + Package);
        CreatePackage(Id + "-other", "other");
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(path)!, "fake.test-1.2.3"), "PK not an archive");
        Assert.IsEmpty(Find());
    }

    [TestMethod]
    public void PropagatesBudgetExhaustionToDiscardPartialResults()
    {
        CreatePackage(Id);
        var budget = new ScanBudget(20, 1);
        Assert.ThrowsExactly<IOException>(() => CodeCacheFiles.Find(_profile.FullName, budget).ToArray());
        Assert.IsTrue(budget.Exhausted);
    }
}
