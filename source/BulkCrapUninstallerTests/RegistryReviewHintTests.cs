using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Win32;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Junk;
using UninstallTools.Junk.Containers;
using UninstallTools.Junk.Finders.Registry;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class RegistryReviewHintTests
{
    private readonly ReinstalledProduct _registration = new();
    private readonly DirectoryInfo _root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "bcu-manual-review-" + Guid.NewGuid().ToString("N")));
    private readonly string _name = "BcuArchive" + Guid.NewGuid().ToString("N");
    private readonly ApplicationUninstallerEntry _app = new() { IsRegistered = true };
    private readonly InventorySnapshot _snapshot = new([new ApplicationUninstallerEntry { DisplayName = "Other" }], true);

    private string Executable => Path.Combine(_root.FullName, _name + ".exe");
    private string Settings => @"Software\" + _name;
    private string Association => @"Software\Classes\" + _name;

    [TestInitialize]
    public void Initialize()
    {
        _app.DisplayName = _name;
        _app.InstallLocation = _root.FullName;
        _app.DisplayIcon = Executable;
        _app.RegistryPath = _registration.FullName;
    }

    [TestCleanup]
    public void Cleanup()
    {
        _registration.Cleanup();
        foreach (var suffix in new[] { ".ZIP", ".REV", "PDF", "Unrelated" })
            Registry.CurrentUser.DeleteSubKeyTree(Association + suffix, false);
        Registry.CurrentUser.DeleteSubKeyTree(Settings, false);
        _root.Delete(true);
    }

    private CleanupReview Scan(bool deep = true)
    {
        var scanner = new RegistryNameHints([_app], SoftwareRegKeyScanner.KeyCu) { IncludeRelatedKeys = deep };
        scanner.Setup([]);
        return new CleanupReview(_snapshot, _ => scanner.FindJunk(_app), afterUninstall: true)
        {
            SaveRegistry = key => AutomaticRegistryBackup.Save(key, _root.FullName)
        };
    }

    [TestMethod]
    public void DottedAndJoinedAssociationsAndNestedSettingsAreVisibleForManualChoice()
    {
        using var settings = Registry.CurrentUser.CreateSubKey(Settings + @"\Preferences");
        settings.SetValue("Theme", "Light");
        using var zip = Registry.CurrentUser.CreateSubKey(Association + @".ZIP\shell\open\command");
        zip.SetValue("", $"\"{Executable}\" \"%1\"");
        using var icon = Registry.CurrentUser.CreateSubKey(Association + @".ZIP\DefaultIcon");
        icon.SetValue("", $"\"{Executable}\",0");
        using var rev = Registry.CurrentUser.CreateSubKey(Association + ".REV");
        rev.SetValue("", "Archived data");
        using var pdf = Registry.CurrentUser.CreateSubKey(Association + "PDF");
        pdf.SetValue("", "Document");
        using var unrelated = Registry.CurrentUser.CreateSubKey(Association + "Unrelated");
        Assert.IsEmpty(Scan(false).Candidates);
        var review = Scan();
        Assert.IsEmpty(review.Warnings);
        Assert.IsEmpty(review.AutomaticItems);
        Assert.IsTrue(review.Candidates.All(item => !item.Confidence.Recommended));
        var keys = review.Candidates.Cast<RegistryKeyJunk>().ToArray();
        CollectionAssert.AreEquivalent(new[] { _name, _name + ".ZIP", _name + ".REV", _name + "PDF" },
            keys.Select(key => key.RegKeyName).ToArray());
        var selected = keys.Single(key => key.RegKeyName == _name + ".ZIP");
        Assert.IsFalse(RegistryRemoval.Allows(new RegistryKeyJunk(selected.FullRegKeyPath, _app, selected.Source)));
        Assert.IsTrue(review.TryBeginRemoval(_snapshot, [selected], () => { }));
        review.Process(selected);
        Assert.IsFalse(selected.RegKeyExists());
        Assert.Contains(@"shell\open\command", File.ReadAllText(review.RegistryBackups.Single()));
        Assert.AreEqual("Light", settings.GetValue("Theme"));
        Assert.AreEqual("Document", pdf.GetValue(""));
    }

    [TestMethod]
    public void ForeignCommandsLiveExecutablesAndChangesAfterReviewAreNotRemoved()
    {
        using var key = Registry.CurrentUser.CreateSubKey(Association + @".REV\shell\open\command");
        key.SetValue("", @"""C:\Other\program.exe"" ""%1""");
        using var settings = Registry.CurrentUser.CreateSubKey(Settings + @"\Preferences");
        settings.SetValue("InstallDir", @"C:\Other");
        Assert.IsEmpty(Scan().Candidates);
        key.SetValue("", $"\"{Executable}\" \"%1\"");
        File.WriteAllText(Executable, "live");
        Assert.IsEmpty(Scan().Candidates);
        File.Delete(Executable);
        var review = Scan();
        var selected = review.Candidates.Single();
        Assert.IsTrue(review.TryBeginRemoval(_snapshot, [selected], () => { }));
        key.SetValue("DelegateExecute", "other");
        Assert.Throws<IOException>(() => review.Process(selected));
        Assert.AreEqual("other", key.GetValue("DelegateExecute"));
        Assert.IsEmpty(review.RegistryBackups);
    }
}
