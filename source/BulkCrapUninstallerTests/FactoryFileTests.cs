using System;
using System.IO;
using System.Linq;
using Klocman;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Junk;
using UninstallTools.Junk.Finders.Drive;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class FactoryFileTests
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("bcu-originals-");
    private readonly ReinstalledProduct _registration = new();
    private readonly ApplicationUninstallerEntry _other = new() { DisplayName = "Something else" };
    private readonly ApplicationUninstallerEntry _app = new()
    {
        DisplayName = "Notepad++ (64-bit x64)", Publisher = "Notepad++ Team", IsRegistered = true
    };

    [TestInitialize]
    public void Initialize()
    {
        _app.RegistryPath = _registration.FullName;
        _app.UninstallerLocation = _root.CreateSubdirectory("install").FullName;
    }

    [TestCleanup]
    public void Cleanup()
    {
        _registration.Cleanup();
        _root.Delete(true);
    }

    private void Capture() => FactoryFile.Capture(_app, _root.FullName, _root.FullName);

    private CleanupReview Review(InventorySnapshot inventory) =>
        new(inventory, report => JunkManager.ScanWith([_app], [_other], _ => { },
            [new ApplicationDataHints([_app], [_root.FullName])], report), afterUninstall: true);

    private string EditorFiles()
    {
        const string defaults = """<NotepadPlus><Languages><Language name="Example"/></Languages></NotepadPlus>""";
        var profile = _root.CreateSubdirectory("Notepad++");
        var install = _app.UninstallerLocation!;
        File.WriteAllText(Path.Combine(install, "notepad++.exe"), "fixture");
        File.WriteAllText(Path.Combine(install, "langs.model.xml"), defaults);
        var path = Path.Combine(profile.FullName, "langs.xml");
        File.WriteAllText(path, defaults);
        File.WriteAllText(Path.Combine(profile.FullName, "contextMenu.xml"), "<MyMenu/>");
        File.WriteAllText(Path.Combine(profile.CreateSubdirectory("backup").FullName, "new 1"), "unfinished");
        return path;
    }

    [TestMethod]
    public void MatchSpecificTemplateBeforeUninstallAndNeverSelectAnEditedCopy()
    {
        var file = EditorFiles();
        var inventory = new InventorySnapshot([_other], true);
        Assert.IsEmpty(Review(inventory).AutomaticItems);
        Capture();
        Assert.AreEqual(file, Review(inventory).AutomaticItems.Single().GetDisplayName());
        _other.DisplayName = "Notepad++ (32-bit)";
        Assert.IsEmpty(Review(inventory).AutomaticItems);
        _other.DisplayName = "Something else";
        File.AppendAllText(file, "<!-- personal -->");
        Assert.IsEmpty(Review(inventory).AutomaticItems);
        Capture();
        Assert.IsEmpty(Review(inventory).AutomaticItems);
    }

    [TestMethod]
    public void AChangeAfterApprovalSurvivesEvenWhenFileSizeAndTimeAreRestored()
    {
        var file = EditorFiles();
        var inventory = new InventorySnapshot([_other], true);
        Capture();
        var review = Review(inventory);
        Assert.IsTrue(review.TryBeginRemoval(inventory, review.AutomaticItems, () => { }));
        var time = File.GetLastWriteTimeUtc(file);
        File.WriteAllText(file, File.ReadAllText(file).Replace("Example", "Changed", StringComparison.Ordinal));
        File.SetLastWriteTimeUtc(file, time);
        Assert.Throws<IOException>(() => review.Process(review.Actions.Single()));
        Assert.Contains("Changed", File.ReadAllText(file));
    }

    [TestMethod]
    public void RecognitionRequiresTheRegisteredVendorAndNoOtherOwner()
    {
        EditorFiles();
        _app.Publisher = "Another team";
        Capture();
        Assert.IsEmpty(_app.FactoryFiles);
        _app.Publisher = "Notepad++ Team";
        _app.IsProtected = true;
        Capture();
        Assert.IsEmpty(_app.FactoryFiles);
        _app.IsProtected = false;
        _app.IsRegistered = false;
        Capture();
        Assert.IsEmpty(_app.FactoryFiles);
    }

    [TestMethod]
    public void SilentProfileDeletionIsNotOfferedForTheEditor()
    {
        _app.UninstallString = @"C:\Editor\uninstall.exe";
        _app.QuietUninstallString = _app.UninstallString + " /S";
        Assert.IsFalse(_app.QuietUninstallPossible);
        _app.DisplayName = "Another editor";
        Assert.IsTrue(_app.QuietUninstallPossible);
    }

    [TestMethod]
    public void OnlyPristineVersionedFilesQualify()
    {
        _app.DisplayName = "Audacity 3.7.9";
        _app.DisplayVersion = "3.7.9";
        _app.Publisher = "Audacity Team";
        var profile = _root.CreateSubdirectory("Audacity");
        var file = Path.Combine(profile.FullName, "pluginsettings.cfg");
        File.WriteAllText(file, "pluginsettingsversion=1.0\r\n");
        File.WriteAllText(Path.Combine(profile.FullName, "audiocom_sync.db"), "a pending project");
        Capture();
        Assert.HasCount(1, _app.FactoryFiles);
        _app.DisplayVersion = "4.0";
        Capture();
        Assert.IsEmpty(_app.FactoryFiles);
        _app.DisplayVersion = "3.7.9";
        File.AppendAllText(file, "my settings");
        Capture();
        Assert.IsEmpty(_app.FactoryFiles);
    }

    [TestMethod]
    public void NeverSweepDocumentsOrAcceptLogNamesWithoutLogContent()
    {
        _app.DisplayName = "ShareX";
        _app.Publisher = "ShareX Team";
        _app.DisplayVersion = "22.5.0";
        var documents = _root.CreateSubdirectory("Documents");
        var profile = documents.CreateSubdirectory("ShareX");
        var logs = profile.CreateSubdirectory("Logs");
        File.WriteAllText(Path.Combine(profile.FullName, "ApplicationConfig.json"), "{}");
        File.WriteAllText(Path.Combine(profile.FullName, "History.db"), "not empty");
        File.WriteAllText(Path.Combine(logs.FullName, "ShareX-Log-2025-10.txt"), "my personal notes");
        const string log = "2025-11-01 10:00:00.000 - ShareX starting.\n2025-11-01 10:00:00.001 - Version: 22.5\n2025-11-01 10:00:00.002 - Build: Release\n";
        File.WriteAllText(Path.Combine(logs.FullName, "ShareX-Log-2025-11.txt"), log);
        File.WriteAllText(Path.Combine(logs.FullName, "ShareX-Log-2025-12.txt"), log + "private notes");
        FactoryFile.Capture(_app, _root.FullName, documents.FullName);
        Assert.HasCount(1, _app.FactoryFiles);
        var inventory = new InventorySnapshot([_other], true);
        var review = Review(inventory);
        var candidate = review.AutomaticItems.Single().GetDisplayName();
        Assert.IsTrue(candidate.EndsWith("2025-11.txt", StringComparison.Ordinal));
        Assert.IsTrue(RecoveryData.IsProtectedPath(candidate));
        Assert.IsTrue(review.TryBeginRemoval(inventory, review.AutomaticItems, () => { }));
        File.AppendAllText(candidate, "new note");
        Assert.Throws<IOException>(() => review.Process(review.Actions.Single()));
        Assert.IsTrue(File.Exists(candidate));
    }

    [TestMethod]
    public void TheDocumentsExceptionDoesNotCoverBackupOrNestedDocuments()
    {
        var documents = _root.CreateSubdirectory("Documents").FullName;
        foreach (var nested in new[] { "Backup", "Documents", "Unsaved", "Projects" })
            Assert.IsTrue(RecoveryData.IsProtectedPath(Path.Combine(documents, "ShareX", nested, "History.db"), documents));
    }
}
