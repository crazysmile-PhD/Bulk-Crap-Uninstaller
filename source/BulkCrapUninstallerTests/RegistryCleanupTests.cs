using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Win32;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Junk;
using UninstallTools.Junk.Confidence;
using UninstallTools.Junk.Containers;
using UninstallTools.Junk.Finders.Registry;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class RegistryCleanupTests
{
    private readonly string _path = $@"Software\BCU.RegistryCleanup.{Guid.NewGuid():N}";
    private readonly ApplicationUninstallerEntry _app = new() { DisplayName = "ExampleEditor", InstallLocation = @"C:\Apps\Editor" };

    [TestCleanup]
    public void Cleanup() => Registry.CurrentUser.DeleteSubKeyTree(_path, false);

    private RegistryKey Create(string subkey) =>
        Registry.CurrentUser.CreateSubKey(_path + "\\" + subkey, true, RegistryOptions.Volatile);

    [TestMethod]
    public void RegistryAliasesCannotBypassAnUncheckedChildAndLiteralSlashesArePreserved()
    {
        var parent = new RegistryKeyJunk(@"HKCU\Software\Fixture", _app, null);
        var child = new RegistryKeyJunk(@"HKEY_CURRENT_USER\Software\Fixture\Key/Name ", _app, null);
        Assert.AreEqual("Key/Name ", child.RegKeyName);
        Assert.AreEqual(parent.FullRegKeyPath, child.RegKeyParentPath);
        Assert.IsTrue(CleanupSelection.HasConflict([parent, child], [parent]));

        var other = new ApplicationUninstallerEntry { RegistryPath = child.FullRegKeyPath };
        var ownership = new CleanupOwnership([_app, other]);
        Assert.IsFalse(ownership.CanRemove(parent));
        Assert.IsTrue(ownership.CanRemove(new RegistryKeyJunk(@"HKCU\Software\Fixture\Key", _app, null)));
    }

    [TestMethod]
    public void SoftwareRootsAreEnumeratedOnceAndEachRequiresItsOwnEvidence()
    {
        using var first = Create(@"First\Settings");
        using var second = Create(@"Second\Settings");
        first.SetValue("InstallDir", _app.InstallLocation);
        second.SetValue("InstallDir", _app.InstallLocation + "Plus");
        var other = new ApplicationUninstallerEntry { DisplayName = "BrowserSuite", InstallLocation = _app.InstallLocation + "Plus" };
        var root = @"HKEY_CURRENT_USER\" + _path;
        var scanner = new SoftwareRegKeyScanner([root + @"\First", root + @"\Second"]);
        scanner.Setup([_app, other]);
        var match = scanner.FindJunk(_app).Single();
        Assert.AreEqual(first.Name, match.GetDisplayName());
        Assert.IsTrue(match.Confidence.ConfidenceParts.Contains(ConfidenceRecords.ExplicitConnection));

        using var later = Create(@"First\Additional");
        later.SetValue("ExePath", other.InstallLocation + @"\Browser.exe");
        Assert.AreEqual(second.Name, scanner.FindJunk(other).Single().GetDisplayName());
        scanner.Setup([other]);
        Assert.AreEqual(2, scanner.FindJunk(other).Count());
    }

    [TestMethod]
    public void AnotherProductsLocationsProtectTheEntireContainingKeyButNotItsSibling()
    {
        using var parent = Create("ExampleEditor");
        using var plugin = Create(@"ExampleEditor\Components\Plugin");
        using var preferences = Create(@"ExampleEditor\Preferences");
        var other = new ApplicationUninstallerEntry { DisplayName = "BrowserSuite", InstallLocation = _app.InstallLocation + @"\Browser" };
        parent.SetValue("InstallDir", _app.InstallLocation);
        plugin.SetValue("ExePath", other.InstallLocation + @"\Browser.exe");
        preferences.SetValue("InstallDir", _app.InstallLocation);
        var scanner = new SoftwareRegKeyScanner([@"HKEY_CURRENT_USER\" + _path]);
        scanner.Setup([_app, other]);
        Assert.AreEqual(preferences.Name, scanner.FindJunk(_app).Single().GetDisplayName());
        Assert.AreEqual(plugin.Name, scanner.FindJunk(other).Single().GetDisplayName());
    }

    [TestMethod]
    public void ConflictingUnattributedDescendantPreventsPreselectionOfParent()
    {
        using var parent = Create("ExampleEditor");
        using var child = Create(@"ExampleEditor\Integration");
        parent.SetValue("InstallDir", _app.InstallLocation);
        child.SetValue("InstallDir", @"C:\Different\Programs");
        var scanner = new SoftwareRegKeyScanner([@"HKEY_CURRENT_USER\" + _path]);
        scanner.Setup([_app]);
        var candidate = scanner.FindJunk(_app).Single();
        Assert.AreEqual(parent.Name, candidate.GetDisplayName());
        Assert.IsTrue(candidate.Confidence.GetConfidence() < ConfidenceLevel.Good);
    }

    [TestMethod]
    public void ProgramRootsAndSharedInstallationsCannotClaimUnrelatedSoftwareKeys()
    {
        using var key = Create("Sample");
        key.SetValue("InstallDir", @"C:\Apps\Editor\Data");
        var scanner = new SoftwareRegKeyScanner([@"HKEY_CURRENT_USER\" + _path], [@"C:\Apps"]);
        var other = new ApplicationUninstallerEntry { InstallLocation = _app.InstallLocation };
        scanner.Setup([_app, other]);
        Assert.IsFalse(scanner.FindJunk(_app).Any());
        foreach (var root in new[] { @"C:\", @"C:\Apps", @"C:\Apps\Editor\..\" })
        {
            _app.InstallLocation = root;
            scanner.Setup([_app]);
            Assert.IsFalse(scanner.FindJunk(_app).Any());
        }
    }

    [TestMethod]
    public void ModifiedReviewedKeyBlocksDeletion()
    {
        using var key = Create("Settings");
        var candidate = new RegistryKeyJunk(key.Name, _app, null);
        var snapshot = new InventorySnapshot([_app], true);
        var review = new CleanupReview(snapshot, _ => [candidate]);
        key.SetValue("NewValue", "changed");
        Assert.IsTrue(review.TryBeginRemoval(snapshot, [candidate], () => { }));
        Assert.Throws<IOException>(() => review.Process(candidate));
        Assert.AreEqual("changed", key.GetValue("NewValue"));
    }

    [TestMethod]
    public void ChangedCoveredValueBlocksRemovalOfSelectedAncestor()
    {
        using var parent = Create("Container");
        using var key = Create(@"Container\Settings");
        key.SetValue("Name", "old");
        var folder = new RegistryKeyJunk(parent.Name, _app, null);
        var value = new RegistryValueJunk(key.Name, "Name", _app, null);
        var snapshot = new InventorySnapshot([_app], true);
        var review = new CleanupReview(snapshot, _ => [folder, value]);
        key.SetValue("Name", "replacement");
        Assert.IsTrue(review.TryBeginRemoval(snapshot, review.Candidates, () => { }));
        Assert.Throws<IOException>(() => review.Process(folder));
        Assert.AreEqual("replacement", key.GetValue("Name"));
    }

    [TestMethod]
    public void SeparateUnchangedValuesCanBeRemovedWithoutAffectingTheirNeighbors()
    {
        using var key = Create("Settings");
        key.SetValue("Data", new byte[] { 1, 2, 3 });
        key.SetValue("Names", new[] { "example", "other" });
        key.SetValue("Keep", "safe");
        var data = new RegistryValueJunk(key.Name, "Data", _app, null);
        var names = new RegistryValueJunk(key.Name, "Names", _app, null);
        var snapshot = new InventorySnapshot([_app], true);
        var review = new CleanupReview(snapshot, _ => [data, names]);
        Assert.IsTrue(review.TryBeginRemoval(snapshot, review.Candidates, () => { }));
        foreach (var item in review.Actions) review.Process(item);
        CollectionAssert.AreEqual(new[] { "Keep" }, key.GetValueNames());
    }
}
