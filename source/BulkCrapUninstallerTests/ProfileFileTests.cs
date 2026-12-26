using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Junk;
using UninstallTools.Junk.Containers;
using UninstallTools.Junk.Finders.Drive;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class ProfileFileTests
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("bcu-profile-");
    private readonly ReinstalledProduct _registration = new();
    private readonly ApplicationUninstallerEntry _app = new()
    {
        DisplayName = "Microsoft Visual Studio Code (User)", Publisher = "Microsoft Corporation"
    };
    private readonly ApplicationUninstallerEntry _other = new() { DisplayName = "Other Player" };

    [TestCleanup]
    public void Cleanup()
    {
        _registration.Cleanup();
        _root.Delete(true);
    }

    private CleanupReview Review(bool enabled = true, bool after = true)
    {
        _app.RegistryPath = _registration.FullName;
        _app.IsRegistered = true;
        var inventory = new InventorySnapshot([_other], true);
        var scanner = new ApplicationDataHints([_app], [_root.FullName])
        {
            RoamingRoot = _root.FullName, HomeRoot = _root.FullName, IncludeProfileData = enabled
        };
        return new CleanupReview(inventory, report =>
            JunkManager.ScanWith([_app], [_other], _ => { }, [scanner], report), afterUninstall: after);
    }

    private string Write(string name, string content)
    {
        var path = Path.Combine(_root.FullName, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    [TestMethod]
    public void OnlySettingsAreAutomaticAfterOptInAndCompletedUninstall()
    {
        const string content = """{"editor.fontSize":14,}""";
        var path = Write(@"Code\User\settings.json", content);
        Write(@"Code\User\History\prior.json", content);
        Write(@"Code\User\snippets\original.json", content);
        Write(@"Code\Backups\work\settings.json", content);
        Write(@"Code\User\workspaceStorage\data.json", content);
        Write(@"Code\User\my-script.js", "let x = 1;");
        Assert.IsEmpty(Review(false).Candidates.Where(x => x.Source is ProfileFile));
        Assert.IsEmpty(Review(after: false).AutomaticItems);
        var review = Review();
        Assert.IsEmpty(review.Warnings);
        var file = (FileSystemJunk)review.AutomaticItems.Single();
        Assert.AreEqual(path, file.ReviewedPath);
        var source = (ProfileFile)file.Source!;
        Assert.IsTrue(source.Describes(file));
        File.WriteAllText(path, """{"editor.fontSize":16,}""");
        Assert.IsFalse(source.Describes(file));
        _other.DisplayName = "Microsoft Visual Studio Code";
        _other.Publisher = "Microsoft Corporation";
        Assert.IsEmpty(Review().AutomaticItems);
    }

    [TestMethod]
    public void SkipUnrecognizedOrMixedContent()
    {
        foreach (var json in new[] { "not json", """{"draft":"ideas"}""", """{"editor.tabSize":2,"notes":["my project"]}""",
                     """{"editor.tabSize":2,"editor.tabSize":3}""", """{"editor.tabSize":2 /* my notes */}""" })
        {
            Write(@"Code\User\settings.json", json);
            Assert.IsEmpty(Review().AutomaticItems);
        }
    }

    [TestMethod]
    public void DiagramSettingsRequireRecognizedFieldsAndNeverFollowPaths()
    {
        _app.DisplayName = "draw.io 33.0.9";
        _app.Publisher = "JGraph";
        const string settings = """{"lastWinSize":"800,600,-1,0,false,false","blessedPaths":["C:\\Projects\\Plan.drawio"]}""";
        var path = Write(@"draw.io\config.json", settings);
        Write(@"draw.io\Plan.drawio", "<graph />");
        Assert.AreEqual(path, Review().AutomaticItems.Single().GetDisplayName());
        Write(@"draw.io\config.json", settings[..^1] + ",\"scratchpad\":\"work\"}");
        Assert.IsEmpty(Review().AutomaticItems);
    }

    [TestMethod]
    public void VaultHistoryNeverSelectsTheVaultOrCustomFiles()
    {
        _app.DisplayName = "Obsidian";
        _app.Publisher = "Obsidian";
        var path = Write(@"obsidian\obsidian.json", """{"vaults":{"ca56522493f34365":{"path":"C:\\Notes","ts":125,"open":true}}}""");
        Write(@"obsidian\notes.md", "keep");
        Write(@"obsidian\snapshots\test.md", "keep");
        Write(@"obsidian\.obsidian\plugins\personal.js", "keep");
        Assert.AreEqual(path, Review().AutomaticItems.Single().GetDisplayName());
        Write(@"obsidian\obsidian.json", """{"vaults":{},"unpublished":"keep"}""");
        Assert.IsEmpty(Review().AutomaticItems);
        _app.Publisher = "Unknown";
        Write(@"obsidian\obsidian.json", """{"vaults":{}}""");
        Assert.IsEmpty(Review().AutomaticItems);
    }
}
