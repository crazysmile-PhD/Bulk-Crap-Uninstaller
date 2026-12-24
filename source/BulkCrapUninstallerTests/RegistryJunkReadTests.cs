using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Win32;
using Klocman;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Junk;
using UninstallTools.Junk.Confidence;
using UninstallTools.Junk.Containers;
using UninstallTools.Junk.Finders.Registry;

#nullable enable annotations
namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class RegistryJunkReadTests
{
    private string? _path;
    private readonly ApplicationUninstallerEntry _app = new() { DisplayName = "ExampleEditor", InstallLocation = @"C:\Apps\Editor" };

    [TestCleanup]
    public void Cleanup()
    {
        if (_path != null) Registry.CurrentUser.DeleteSubKeyTree(_path, false);
    }

    private RegistryKey Create(string subkey)
    {
        _path ??= $@"Software\BCU.RegistryCleanup.{Guid.NewGuid():N}";
        return Registry.CurrentUser.CreateSubKey(_path + "\\" + subkey, true, RegistryOptions.Volatile);
    }

    [TestMethod]
    public void MissingOptionalKeyDoesNotReusePreviousResults()
    {
        using (var key = Create(@"Optional\Settings"))
            key.SetValue("InstallDir", _app.InstallLocation);
        var scanner = new SoftwareRegKeyScanner([@"HKEY_CURRENT_USER\" + _path + @"\Optional"]);
        scanner.Setup([_app]);
        Assert.AreEqual(1, scanner.FindJunk(_app).Count());

        Registry.CurrentUser.DeleteSubKeyTree(_path + @"\Optional");
        scanner.Setup([_app]);
        Assert.AreEqual(0, scanner.FindJunk(_app).Count());
    }

    private sealed class UnavailableRegistrySource(Exception failure) : IJunkCreator
    {
        public string CategoryName => "Unavailable";
        public void Setup(ICollection<ApplicationUninstallerEntry> allUninstallers) => throw failure;
        public IEnumerable<IJunkResult> FindJunk(ApplicationUninstallerEntry target) =>
            throw new AssertFailedException("A failed scanner was reused.");
    }

    [TestMethod]
    public void RegistryReadFailuresReachCleanupReviewAndOtherScannersContinue()
    {
        using var key = Create(@"Optional\Settings");
        key.SetValue("InstallDir", _app.InstallLocation);
        var errors = new List<Exception>();
        Exception[] failures = [new UnauthorizedAccessException(), new IOException(), new SecurityException()];
        var scanners = failures.Select<Exception, IJunkCreator>(error => new UnavailableRegistrySource(error))
            .Append(new SoftwareRegKeyScanner([@"HKEY_CURRENT_USER\" + _path + @"\Optional"]));

        var results = JunkManager.FindJunk([_app], new[] { _app }, _ => { }, scanners, errors.Add).ToList();

        CollectionAssert.AreEqual(failures, errors);
        Assert.HasCount(1, results);
    }

    [TestMethod]
    public void CancellationDuringRegistryEnumerationIsNotAReadFailure()
    {
        var scanner = new UnavailableRegistrySource(new OperationCanceledException());
        var errors = new List<Exception>();
        Assert.Throws<OperationCanceledException>(() =>
            JunkManager.FindJunk([], Array.Empty<ApplicationUninstallerEntry>(), _ => { }, new[] { scanner }, errors.Add).ToList());
        Assert.HasCount(0, errors);
    }

    [TestMethod]
    [DataRow(@"HKLM\SOFTWARE\Microsoft\RADAR\HeapLeakDetection\DiagnosedApplications\Editor.exe")]
    [DataRow(@"HKLM\SOFTWARE\Wow6432Node\Microsoft\RADAR")]
    [DataRow(@"HKCU\Software\Microsoft\Windows\Windows Error Reporting\LocalDumps\Editor.exe")]
    [DataRow(@"HKLM\SOFTWARE\Microsoft\Tracing\Editor_RASAPI32")]
    [DataRow(@"HKCU\Software\Microsoft\Internet Explorer\LowRegistry\Audio\PolicyConfig\PropertyStore\Editor")]
    [DataRow(@"HKCU\Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers")]
    [DataRow(@"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\UserAssist\Count")]
    [DataRow(@"HKLM\System\CurrentControlSet\Services\EventLog\Application\Editor")]
    [DataRow(@"HKLM\System\ControlSet001\Services\SharedAccess\Parameters\FirewallPolicy\FirewallRules")]
    [DataRow(@"HKCU\Software\Policies\Editor")]
    public void IndirectCandidatesCannotDeleteWindowsOwnedState(string path)
    {
        Assert.IsFalse(RegistryRemoval.Allows(new RegistryKeyJunk(path, _app, null)));
        Assert.IsFalse(RegistryRemoval.Allows(new RegistryValueJunk(path, "Editor", _app, null)));
    }

    [TestMethod]
    public void WindowsReportsCannotBelongToAnAppByExecutableNameAlone()
    {
        foreach (var type in new[] { Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.CommonApplicationData })
        {
            var root = Environment.GetFolderPath(type);
            var report = Path.Combine(root, @"Microsoft\Windows\WER\ReportQueue\AppCrash_Editor_123");
            Assert.IsFalse(RemovalLocations.Default.Allows(report, true));
            Assert.IsFalse(RemovalLocations.Default.Allows(Path.Combine(report, "Report.wer"), false));
        }
    }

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
    public void DeeperAndExcludedBranchesCanVetoButNeverNominateAProductKey()
    {
        var other = new ApplicationUninstallerEntry { DisplayName = "BrowserSuite", InstallLocation = @"C:\Apps\Browser" };
        using var parent = Create("ExampleEditor");
        using var components = Create(@"ExampleEditor\Components");
        using var deep = Create(@"ExampleEditor\Components\Plugins\Browser");
        using var sibling = Create(@"ExampleEditor\Preferences");
        using var ignored = Create(@"ExampleEditor\Preferences\Classes\Registration");
        using var safe = Create(@"ExampleEditor\Backups");
        using var safeChild = Create(@"ExampleEditor\Backups\Subfolder\Versions");
        parent.SetValue("InstallDir", _app.InstallLocation);
        components.SetValue("InstallDir", _app.InstallLocation);
        sibling.SetValue("InstallDir", _app.InstallLocation);
        safe.SetValue("InstallDir", _app.InstallLocation);
        safeChild.SetValue("InstallDir", _app.InstallLocation);
        deep.SetValue("InstallDir", other.InstallLocation);
        ignored.SetValue("InstallDir", other.InstallLocation);
        var scanner = new SoftwareRegKeyScanner([@"HKEY_CURRENT_USER\" + _path]);
        scanner.Setup([_app, other]);
        CollectionAssert.AreEqual(new[] { safe.Name }, scanner.FindJunk(_app).Select(entry => entry.GetDisplayName()).ToArray());
        Assert.IsFalse(scanner.FindJunk(other).Any());
    }

    [TestMethod]
    public void UnlistedGrandchildChangesBlockDeletionOfReviewedKey()
    {
        using var parent = Create("ExampleEditor");
        using var child = Create(@"ExampleEditor\Components\Plugin");
        var candidate = new RegistryKeyJunk(parent.Name, _app, null);
        var snapshot = new InventorySnapshot([_app], true);
        var review = new CleanupReview(snapshot, _ => [candidate]);
        child.SetValue("NewValue", "new data");
        Assert.IsTrue(review.TryBeginRemoval(snapshot, [candidate], () => { }));
        Assert.Throws<IOException>(() => review.Process(candidate));
        Assert.AreEqual("new data", child.GetValue("NewValue"));
    }

    [TestMethod]
    public void UnchangedNestedKeyCanBeRemovedWithoutTouchingItsSibling()
    {
        using var parent = Create("ExampleEditor");
        using var child = Create(@"ExampleEditor\Components\Plugin");
        using var sibling = Create("ExampleEditorPlus");
        child.SetValue("Data", "owned");
        sibling.SetValue("Data", "keep");
        var candidate = new RegistryKeyJunk(parent.Name, _app, null);
        var snapshot = new InventorySnapshot([_app], true);
        var review = new CleanupReview(snapshot, _ => [candidate]);
        Assert.IsTrue(review.TryBeginRemoval(snapshot, [candidate], () => { }));
        review.Process(candidate);
        Assert.IsFalse(candidate.RegKeyExists());
        Assert.AreEqual("keep", sibling.GetValue("Data"));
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
        key.SetValue("Names", (string[])["example", "other"]);
        key.SetValue("Keep", "safe");
        var data = new RegistryValueJunk(key.Name, "Data", _app, null);
        var names = new RegistryValueJunk(key.Name, "Names", _app, null);
        var snapshot = new InventorySnapshot([_app], true);
        var review = new CleanupReview(snapshot, _ => [data, names]);
        Assert.IsTrue(review.TryBeginRemoval(snapshot, review.Candidates, () => { }));
        foreach (var item in review.Actions) review.Process(item);
        CollectionAssert.AreEqual((string[])["Keep"], key.GetValueNames());
    }
}
