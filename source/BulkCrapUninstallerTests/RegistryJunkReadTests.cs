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
using UninstallTools.Junk.Finders;
using UninstallTools.Junk.Finders.Registry;

#nullable enable annotations
namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class RegistryJunkReadTests
{
    private readonly ReinstalledProduct _registration = new();
    private string? _path;
    private const string InstallDirectory = @"C:\Apps\Editor";
    private readonly ApplicationUninstallerEntry _app = new() { DisplayName = "ExampleEditor", InstallLocation = InstallDirectory };

    [TestCleanup]
    public void Cleanup()
    {
        _registration.Cleanup();
        if (_path != null) Registry.CurrentUser.DeleteSubKeyTree(_path, false);
    }

    private RegistryKey Create(string subkey)
    {
        _path ??= $@"Software\BCU.RegistryCleanup.{Guid.NewGuid():N}";
        return Registry.CurrentUser.CreateSubKey(_path + "\\" + subkey, true, RegistryOptions.Volatile);
    }

    private RegistryNameHints NameHints(params ApplicationUninstallerEntry[] batch)
    {
        _app.IsRegistered = true;
        _app.RegistryPath = _registration.FullName;
        _app.Publisher = "Northwind Inc.";
        var hints = new RegistryNameHints([_app, ..batch], @"HKCU\" + _path);
        hints.Setup([]);
        return hints;
    }

    [TestMethod]
    public void OnlyAdvancedRegistryReviewOffersAPathlessPublisherPrefix()
    {
        using var key = Create("BCUExampleEd");
        key.SetValue("Theme", "Dark");
        NameHints();
        _app.Publisher = _path!.Split('\\')[1];
        _app.DisplayName = "BCUExampleEditor " + Guid.NewGuid().ToString("N");
        var other = new ApplicationUninstallerEntry { DisplayName = "Another program" };
        var snapshot = new InventorySnapshot([other], true);
        CleanupReview Scan(JunkSearchMode mode) => new(snapshot, report =>
            JunkManager.FindJunk([_app], [other], _ => { }, [], report, mode));

        Assert.IsEmpty(Scan(JunkSearchMode.Targeted).Candidates);
        var review = Scan(JunkSearchMode.IncludeRegistryNames);
        Assert.IsTrue(review.ShouldPreview(false));
        var hint = Assert.IsInstanceOfType<RegistryKeyJunk>(review.Candidates.Single());
        Assert.AreEqual(key.Name, hint.FullRegKeyPath, true);
        Assert.IsFalse(hint.Confidence.HasDirectEvidence);
        Assert.AreEqual(ConfidenceLevel.Questionable, hint.Confidence.Level);
        Assert.IsFalse(review.TryBeginRemoval(snapshot, [], () => { }));
        Assert.AreEqual("Dark", key.GetValue("Theme"));
    }

    [TestMethod]
    public void RegistrySuggestionsRequireAProductNameAndOnlyAcceptPrefixesUnderThePublisher()
    {
        using var exact = Create("ExampleEditor");
        using var partial = Create(@"Northwind\ExampleEd");
        using var otherVendor = Create(@"Another\ExampleEd");
        using var arbitrary = Create(@"Northwind\Unknown");
        using var shortName = Create(@"Northwind\Exam");
        using var suffix = Create(@"Northwind\Editor");
        using var rootPrefix = Create("ExampleEd");
        using var subtree = Create(@"Northwind\ExampleEdit\Settings");
        using var path = Create(@"Northwind\ExampleEdi");
        path.SetValue("InstallDir", @"D:\Unrelated");
        using var malformed = Create(@"Northwind\ExampleEditor");
        malformed.SetValue("ExePath", "missing");
        var hints = NameHints();
        CollectionAssert.AreEquivalent(new[] { exact.Name, partial.Name },
            hints.FindJunk(_app).Select(candidate => candidate.GetDisplayName()).ToArray());
    }

    [TestMethod]
    public void InstalledAndRemovedSiblingsBothVetoAmbiguousRegistryNames()
    {
        using var key = Create(@"Northwind\ExampleEd");
        var sibling = new ApplicationUninstallerEntry { DisplayName = "ExampleEditor Pro" };
        var hints = NameHints();
        Assert.HasCount(1, hints.FindJunk(_app));
        hints.Setup([sibling]);
        Assert.IsEmpty(hints.FindJunk(_app));
        Assert.IsEmpty(NameHints(sibling).FindJunk(_app));
        hints.Setup([new ApplicationUninstallerEntry { Publisher = "ExampleEd" }]);
        Assert.IsEmpty(hints.FindJunk(_app));
    }

    [TestMethod]
    public void APortableAppOrAnUnconfirmedRemovalGetsNoNameSuggestions()
    {
        using var key = Create("ExampleEditor");
        var hints = NameHints();
        _app.IsRegistered = false;
        Assert.IsEmpty(hints.FindJunk(_app));
        _app.IsRegistered = true;
        _app.UninstallerKind = UninstallerType.Steam;
        Assert.IsEmpty(hints.FindJunk(_app));
        _app.UninstallerKind = UninstallerType.Msiexec;
        Assert.IsEmpty(hints.FindJunk(_app));
    }

    [TestMethod]
    public void OnlyTheExplicitlyChosenRegistryLeafIsDeleted()
    {
        using var first = Create("ExampleEditor");
        using var second = Create(@"Northwind\ExampleEd");
        second.SetValue("Keep", 123);
        var hints = NameHints();
        var snapshot = new InventorySnapshot([new ApplicationUninstallerEntry { DisplayName = "Other" }], true);
        var review = new CleanupReview(snapshot, _ => hints.FindJunk(_app));
        Assert.HasCount(2, review.Candidates);
        var chosen = review.Candidates.OfType<RegistryKeyJunk>().Single(item => item.FullRegKeyPath == first.Name);
        Assert.IsTrue(review.TryBeginRemoval(snapshot, [chosen], () => { }));
        review.Process(chosen);
        Assert.IsFalse(chosen.RegKeyExists());
        Assert.AreEqual(123, second.GetValue("Keep"));
    }

    [TestMethod]
    [DataRow("child")]
    [DataRow("location")]
    [DataRow("reinstalled")]
    public void ChangedRegistrySuggestionIsPreserved(string change)
    {
        using var leaf = Create(@"Northwind\ExampleEd");
        var hints = NameHints();
        var snapshot = new InventorySnapshot([new ApplicationUninstallerEntry { DisplayName = "Other" }], true);
        var review = new CleanupReview(snapshot, _ => hints.FindJunk(_app));
        var item = review.Candidates.Single();
        Assert.IsTrue(review.TryBeginRemoval(snapshot, [item], () => { }));
        if (change == "child") Create(@"Northwind\ExampleEd\NewChild").Dispose();
        else if (change == "location") leaf.SetValue("InstallPath", @"C:\Other");
        else _registration.Register();
        Assert.Throws<IOException>(() => review.Process(item));
        Assert.IsTrue(((RegistryKeyJunk)item).RegKeyExists());
    }

    private TargetedReferences Targeted(params ApplicationUninstallerEntry[] inventory)
    {
        var scanner = new TargetedReferences([@"HKCU\" + _path], [], []);
        scanner.Setup(inventory);
        return scanner;
    }

    [TestMethod]
    public void TargetedCleanupRequiresAProductPathAndRechecksItBeforeRemoval()
    {
        using var key = Create(_app.DisplayName);
        using var sibling = Create("Editor");
        sibling.SetValue("InstallDir", @"C:\Apps\EditorPlus");
        using var unrelated = Create(@"Unrelated\Other");
        unrelated.SetValue("InstallDir", InstallDirectory);
        var scanner = Targeted(_app);
        Assert.IsEmpty(scanner.FindJunk(_app));

        key.SetValue("InstallDir", InstallDirectory);
        var item = (RegistryKeyJunk)scanner.FindJunk(_app).Single();
        Assert.AreEqual(key.Name, item.FullRegKeyPath);
        Assert.IsTrue(new RemovalPolicy([_app], []).Allows(item));
        RegistryRemoval.VerifyRegistration(item);
        key.SetValue("InstallDir", @"D:\Other");
        Assert.Throws<IOException>(() => RegistryRemoval.VerifyRegistration(item));
        Assert.IsEmpty(scanner.FindJunk(_app));
    }

    [TestMethod]
    public void ASharedDirectoryOrAnotherProductsNestedKeyBlocksTargetedCleanup()
    {
        _app.Publisher = "Company";
        using var product = Create("Company\\" + _app.DisplayName);
        product.SetValue("InstallDir", InstallDirectory);
        var scanner = Targeted(_app);
        Assert.AreEqual(product.Name, scanner.FindJunk(_app).Single().GetDisplayName());
        var other = new ApplicationUninstallerEntry
        {
            DisplayName = "Another application", InstallLocation = InstallDirectory + @"\Other"
        };
        Assert.IsEmpty(Targeted(_app, other).FindJunk(_app));
        using var nested = product.CreateSubKey("Other", true, RegistryOptions.Volatile);
        nested.SetValue("InstallDir", @"D:\Other");
        Assert.IsEmpty(scanner.FindJunk(_app));
    }

    [TestMethod]
    public void TargetedCleanupNeverFollowsProductNamesAsPathsOrUsesGuessedLocations()
    {
        using var key = Create(@"Publisher\Outside");
        key.SetValue("InstallDir", InstallDirectory);
        _app.DisplayName = @"Publisher\Outside";
        var scanner = Targeted(_app);
        Assert.IsEmpty(scanner.FindJunk(_app));
        _app.DisplayName = "Outside";
        _app.Publisher = "Publisher";
        _app.InferInstallLocation(InstallDirectory);
        Assert.IsEmpty(scanner.FindJunk(_app));
    }

    [TestMethod]
    public void ComServerIsLimitedToOnePhysicalLeafAndIsRecheckedAfterReview()
    {
        var clsid = Guid.NewGuid().ToString("B");
        using var owned = Create($@"First\Classes\CLSID\{clsid}\InprocServer32");
        owned.SetValue(null, @"C:\Apps\Editor\Shell\editor.dll");
        owned.SetValue("ThreadingModel", "Both");
        using var other = Create($@"Second\Classes\CLSID\{clsid}\InprocServer32");
        other.SetValue(null, @"D:\Apps\Editor\editor.dll");
        using var sibling = Create($@"First\Classes\WOW6432Node\CLSID\{clsid}\LocalServer32");
        sibling.SetValue(null, @"C:\Apps\EditorPlus\editor.exe");
        using var progId = Create($@"First\Classes\CLSID\{clsid}\ProgID");
        progId.SetValue(null, "Shared.File");
        using var association = Create(@"First\Classes\Shared.File");
        using var metadata = Create($@"First\Classes\TypeLib\{clsid}");

        var scanner = new FileRegistrationScanner(@"HKCU\" + _path + @"\First", @"HKCU\" + _path + @"\Second");
        scanner.Setup([_app]);
        var item = (RegistryKeyJunk)scanner.FindJunk(_app).Single();
        Assert.AreEqual(owned.Name, item.FullRegKeyPath);
        Assert.IsTrue(new RemovalPolicy([_app], []).Allows(item));
        RegistryRemoval.VerifyRegistration(item);

        var shared = new ApplicationUninstallerEntry { InstallLocation = @"C:\Apps\Editor\Other" };
        Assert.IsFalse(new RemovalPolicy([_app, shared], []).Allows(item));
        owned.SetValue(null, @"D:\SomebodyElse\Shell.dll");
        Assert.Throws<IOException>(() => RegistryRemoval.VerifyRegistration(item));
        scanner.Setup([_app]);
        Assert.IsFalse(scanner.FindJunk(_app).Any());
    }

    [TestMethod]
    public void ComServerWithAdditionalOwnersOrDataIsLeftAlone()
    {
        using var versioned = Create($@"Classes\CLSID\{Guid.NewGuid():B}\InprocServer32");
        versioned.SetValue(null, @"C:\Apps\Editor\editor.dll");
        using var version = versioned.CreateSubKey("2.0", true, RegistryOptions.Volatile);
        using var advertised = Create($@"Classes\CLSID\{Guid.NewGuid():B}\InprocServer32");
        advertised.SetValue(null, @"C:\Apps\Editor\editor.dll");
        advertised.SetValue("InprocServer32", "Installer registration");
        using var alternate = Create($@"Classes\CLSID\{Guid.NewGuid():B}\LocalServer32");
        alternate.SetValue(null, @"C:\Apps\Editor\editor.exe");
        alternate.SetValue("ServerExecutable", @"D:\Other.exe");
        using var malformed = Create(@"Classes\CLSID\NotAnId\InprocServer32");
        malformed.SetValue(null, @"C:\Apps\Editor\editor.dll");
        var scanner = new FileRegistrationScanner(@"HKCU\" + _path);
        scanner.Setup([_app]);
        Assert.IsFalse(scanner.FindJunk(_app).Any());
    }

    [TestMethod]
    public void OnlyTheRegistrationValueWithAConfirmedClientCommandCanBeReviewed()
    {
        using var apps = Create("RegisteredApplications");
        apps.SetValue("ExampleEditor", @"Software\AnotherApp\Capabilities");
        apps.SetValue("Exact", @"Software\Clients\Media\Editor\Capabilities");
        apps.SetValue("AppX", @"Software\Classes\Local Settings\Packages\Editor\Capabilities");
        using var open = Create(@"Clients\Media\Editor\shell\open\command");
        open.SetValue(null, "\"C:\\Apps\\Editor\\Editor.exe\" \"%1\"");
        var scanner = new FileRegistrationScanner(@"HKCU\" + _path);
        scanner.Setup([_app]);
        var item = (RegistryValueJunk)scanner.FindJunk(_app).Single();
        Assert.AreEqual(apps.Name, item.FullRegKeyPath);
        Assert.AreEqual("Exact", item.ValueName);
        Assert.IsTrue(RegistryRemoval.Allows(item));
        RegistryRemoval.VerifyRegistration(item);
        open.SetValue(null, @"C:\Apps\Other\Editor.exe");
        Assert.Throws<IOException>(() => RegistryRemoval.VerifyRegistration(item));
        scanner.Setup([_app]);
        Assert.IsFalse(scanner.FindJunk(_app).Any());
    }

    [TestMethod]
    [DataRow(@"HKLM\Software\Classes\CLSID")]
    [DataRow(@"HKLM\Software\Wow6432Node\Classes\CLSID")]
    [DataRow(@"HKCR\.txt")]
    [DataRow(@"HKCU\Software\RegisteredApplications")]
    [DataRow(@"HKCU\Software\Clients\StartMenuInternet\Web")]
    public void UnverifiedAssociationsCannotBeDeletedDirectly(string path)
    {
        Assert.IsFalse(RegistryRemoval.Allows(new RegistryKeyJunk(path, _app, null)));
        Assert.IsFalse(RegistryRemoval.Allows(new RegistryValueJunk(path, "Editor", _app, null)));
    }

    [TestMethod]
    public void MissingOptionalKeyDoesNotReusePreviousResults()
    {
        using (var key = Create(@"Optional\Settings"))
            key.SetValue("InstallDir", InstallDirectory);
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
        key.SetValue("InstallDir", InstallDirectory);
        var errors = new List<Exception>();
        Exception[] failures = [new UnauthorizedAccessException(), new IOException(), new SecurityException()];
        var scanners = failures.Select<Exception, IJunkCreator>(error => new UnavailableRegistrySource(error))
            .Append(new SoftwareRegKeyScanner([@"HKEY_CURRENT_USER\" + _path + @"\Optional"]));

        var results = JunkManager.ScanWith([_app], new[] { _app }, _ => { }, scanners, errors.Add).ToList();

        CollectionAssert.AreEqual(failures, errors);
        Assert.HasCount(1, results);
    }

    [TestMethod]
    public void CancellationDuringRegistryEnumerationIsNotAReadFailure()
    {
        var scanner = new UnavailableRegistrySource(new OperationCanceledException());
        var errors = new List<Exception>();
        Assert.Throws<OperationCanceledException>(() =>
            JunkManager.ScanWith([], Array.Empty<ApplicationUninstallerEntry>(), _ => { }, new[] { scanner }, errors.Add).ToList());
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
        first.SetValue("InstallDir", InstallDirectory);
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
        parent.SetValue("InstallDir", InstallDirectory);
        plugin.SetValue("ExePath", other.InstallLocation + @"\Browser.exe");
        preferences.SetValue("InstallDir", InstallDirectory);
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
        parent.SetValue("InstallDir", InstallDirectory);
        components.SetValue("InstallDir", InstallDirectory);
        sibling.SetValue("InstallDir", InstallDirectory);
        safe.SetValue("InstallDir", InstallDirectory);
        safeChild.SetValue("InstallDir", InstallDirectory);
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
    [TestCategory("P2Regression")]
    [TestCategory("BCU-19")]
    [DataRow("InstallDir", "InstallLocation", "")]
    [DataRow("InstallLocation", "InstallPath", "")]
    [DataRow("InstallPath", "InstallDir", "Component")]
    [DataRow("InstallDir", "InstallPath", "Component")]
    [DataRow("InstallDir", "InstallLocation", @"Sub\Other\Nested")]
    [DataRow("InstallLocation", "InstallPath", @"Sub\Other\Nested")]
    [DataRow("InstallDir", "InstallPath", @"Classes\Skipped")]
    [DataRow("InstallDir", "QuietUninstallString", "Component")]
    [DataRow("InstallDir", "UninstallString", "")]
    public void ConflictingLocationsVetoBothRegistryRecommendations(string own, string field, string descendant)
    {
        using var parent = Create("ExampleEditor");
        using var child = Create(string.IsNullOrEmpty(descendant) ? "ExampleEditor" : @"ExampleEditor\" + descendant);
        parent.SetValue(own, InstallDirectory);
        child.SetValue(field, field is "QuietUninstallString" or "UninstallString"
            ? "\"C:\\Other App\\remove.exe\" /quiet" : @"C:\Other App");
        Assert.IsFalse(TargetedReferences.ReferencesOnly(parent, InstallDirectory));
        Assert.IsTrue(SoftwareRegKeyScanner.HasLocationField(child));
        var scanner = new SoftwareRegKeyScanner([@"HKEY_CURRENT_USER\" + _path]);
        scanner.Setup([_app]);
        var candidate = scanner.FindJunk(_app).Single(item => item.GetDisplayName() == parent.Name);
        Assert.IsFalse(candidate.Confidence.Recommended);
    }

    [TestMethod]
    [TestCategory("P2Regression")]
    [TestCategory("BCU-19")]
    [DataRow("InstallPath", "relative")]
    [DataRow("UninstallString", "unknown.exe /remove")]
    [DataRow("ExePath", "")]
    public void UnknownLocationIsNotEvidenceOfOwnership(string name, string value)
    {
        using var key = Create("ExampleEditor");
        key.SetValue("InstallDir", InstallDirectory);
        key.SetValue(name, value);
        Assert.IsFalse(TargetedReferences.ReferencesOnly(key, InstallDirectory));
        var scanner = new SoftwareRegKeyScanner([@"HKEY_CURRENT_USER\" + _path]);
        scanner.Setup([_app]);
        Assert.IsFalse(scanner.FindJunk(_app).Single().Confidence.Recommended);
    }

    [TestMethod]
    [TestCategory("P2Regression")]
    [TestCategory("BCU-19")]
    public void AChangedCommandInvalidatesAnOtherwiseConsistentProductTree()
    {
        using var key = Create("ExampleEditor");
        key.SetValue("InstallDir", InstallDirectory);
        key.SetValue("InstallLocation", InstallDirectory);
        key.SetValue("UninstallString", $"\"{InstallDirectory}\\uninstall.exe\" /uninstall");
        Assert.IsTrue(TargetedReferences.ReferencesOnly(key, InstallDirectory));
        using var child = Create(@"ExampleEditor\Extensions\Packages\Tools");
        child.SetValue("UninstallString", "\"C:\\Other Product\\remove.exe\" /uninstall");
        Assert.IsFalse(TargetedReferences.ReferencesOnly(key, InstallDirectory));
    }

    [TestMethod]
    [TestCategory("P2Regression")]
    [TestCategory("BCU-19")]
    public void ASecondInstallRootInsideTheFirstVetoesPreselectionAndRevalidation()
    {
        using var parent = Create(_app.DisplayName);
        parent.SetValue("InstallLocation", InstallDirectory);
        var targeted = Targeted(_app);
        var original = (RegistryKeyJunk)targeted.FindJunk(_app).Single();
        RegistryRemoval.VerifyRegistration(original);
        using var child = Create(_app.DisplayName + @"\Sub\Nested\Plugin");
        child.SetValue("InstallPath", InstallDirectory + @"\NewProduct");
        Assert.Throws<IOException>(() => RegistryRemoval.VerifyRegistration(original));
        Assert.IsEmpty(targeted.FindJunk(_app));
        var scanner = new SoftwareRegKeyScanner([@"HKEY_CURRENT_USER\" + _path]);
        scanner.Setup([_app]);
        var candidate = scanner.FindJunk(_app).Single(item => item.GetDisplayName() == parent.Name);
        Assert.IsFalse(candidate.Confidence.Recommended);
    }

    [TestMethod]
    public void ConflictingUnattributedDescendantPreventsPreselectionOfParent()
    {
        using var parent = Create("ExampleEditor");
        using var child = Create(@"ExampleEditor\Integration");
        parent.SetValue("InstallDir", InstallDirectory);
        child.SetValue("InstallDir", @"C:\Different\Programs");
        var scanner = new SoftwareRegKeyScanner([@"HKEY_CURRENT_USER\" + _path]);
        scanner.Setup([_app]);
        var candidate = scanner.FindJunk(_app).Single();
        Assert.AreEqual(parent.Name, candidate.GetDisplayName());
        Assert.IsFalse(candidate.Confidence.Recommended);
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

    private sealed class RecordingKey(string path, ApplicationUninstallerEntry application)
        : RegistryKeyJunk(path, application, null)
    {
        internal int Calls { get; private set; }
        internal override void Delete() => Calls++;
    }

    [TestMethod, TestCategory("RefactorRegression")]
    [DataRow("protected")]
    [DataRow("registration")]
    [DataRow("unchanged")]
    public void BackupMustPreserveOwnershipOfEveryCoveredRegistryItem(string change)
    {
        using var parent = Create("Northwind");
        using var leaf = Create(@"Northwind\ExampleEd");
        var child = NameHints().FindJunk(_app).Single();
        var root = new RecordingKey(parent.Name, new ApplicationUninstallerEntry { DisplayName = "Northwind" });
        root.Confidence.Add(ConfidenceRecords.ExplicitConnection);
        var snapshot = new InventorySnapshot([new ApplicationUninstallerEntry { DisplayName = "Other" }], true);
        var review = new CleanupReview(snapshot, _ => [root, child], afterUninstall: true)
        {
            SaveRegistry = _ =>
            {
                if (change == "protected") _app.IsProtected = true;
                if (change == "registration") _app.IsRegistered = false;
                return "fixture.reg";
            }
        };
        Assert.IsEmpty(CleanupSelection.Recommended(review.Candidates));
        Assert.IsFalse(review.TryBeginRemoval(snapshot, [root], () => Assert.Fail()));
        Assert.IsTrue(review.TryBeginRemoval(snapshot, [root, child], () => { }));
        Assert.AreSame(root, review.Actions.Single());
        var valid = change == "unchanged";
        if (valid) review.Process(root);
        else Assert.Throws<IOException>(() => review.Process(root));
        Assert.AreEqual("fixture.reg", review.RegistryBackups.Single());
        Assert.AreEqual(valid ? 1 : 0, root.Calls);
        Assert.AreEqual(valid ? 2 : 0, review.RemovedCount);
        Assert.IsTrue(root.RegKeyExists());
    }
}
