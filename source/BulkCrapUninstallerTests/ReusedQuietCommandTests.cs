#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Klocman.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Uninstaller;

namespace BulkCrapUninstallerTests;

[TestClass]
[TestCategory("RefactorRegression")]
[TestCategory("BCU-82")]
public sealed class ReusedQuietCommandTests
{
    private readonly DirectoryInfo _root = CleanupFixture.Create("bcu-reused-command-");

    [TestCleanup]
    public void Cleanup() => _root.Delete(true);

    private string Marker(string folder, bool inno = true)
    {
        var path = Path.Combine(_root.CreateSubdirectory(folder).FullName, inno ? "unins000.exe" : "remove.exe");
        File.WriteAllText(path, "");
        if (inno) File.WriteAllText(Path.ChangeExtension(path, ".dat"), "");
        return $"\"{path}\"";
    }

    private sealed class Source(ApplicationUninstallerEntry entry) : IIndependantUninstallerFactory
    {
        public string DisplayName => "Fixture";
        public IList<ApplicationUninstallerEntry> GetUninstallerEntries(ListGenerationProgress.ListGenerationCallback callback) => [entry];
    }

    private static ApplicationUninstallerEntry Scan(ApplicationUninstallerEntry entry, bool enabled = true) =>
        ApplicationUninstallerFactory.GetUninstallerEntries(_ => { }, new ApplicationDiscoveryOptions
        {
            GenerateQuietCommands = enabled, LoadIcons = false, ScanRegistry = false, ScanDrives = false, StartupSources = []
        }, [new Source(entry)], e => throw e).Single();

    [TestMethod]
    [DataRow(true, true)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    public void ReusedEntryResolvesBothModesLikeFreshDiscovery(bool inno, bool generate)
    {
        var first = Scan(new() { DisplayName = "App", UninstallString = Marker("a") });
        Assert.IsTrue(first.HasGeneratedQuietCommand);
        var second = Marker("b", inno);
        first.UninstallString = second;
        Assert.IsNull(first.QuietUninstallString);
        Assert.IsFalse(first.HasGeneratedQuietCommand);
        Assert.IsFalse(first.QuietUninstallPossible);

        var updated = Scan(first, generate);
        var fresh = Scan(new() { DisplayName = "App", UninstallString = second }, generate);
        Assert.AreEqual(fresh.InstallLocation, updated.InstallLocation);
        Assert.AreEqual(fresh.UninstallerKind, updated.UninstallerKind);
        Assert.AreEqual(fresh.QuietUninstallString, updated.QuietUninstallString);
        Assert.AreEqual(generate && inno, updated.HasGeneratedQuietCommand);
        foreach (var quiet in new[] { false, true })
        {
            var start = UninstallManager.CreateStartInfo(updated, quiet, _root.FullName);
            Assert.AreEqual(second.Trim('"'), start.FileName);
        }
    }

    [TestMethod]
    public void ReusedEntryRespectsExplicitKindAndVendorOverrideEvenWithMatchingText()
    {
        var row = Scan(new() { DisplayName = "Fixture", UninstallerKind = UninstallerType.Nsis, UninstallString = Marker("a", false) });
        Assert.IsTrue(row.HasGeneratedQuietCommand);
        row = Scan(row, false);
        Assert.IsNull(row.QuietUninstallString);
        row = Scan(row);
        var vendorCommand = row.QuietUninstallString;
        Assert.IsNotNull(vendorCommand);
        row.QuietUninstallString = vendorCommand;
        row.UninstallString = Marker("b", false);
        Assert.IsFalse(row.HasGeneratedQuietCommand);
        Assert.AreEqual(UninstallerType.Nsis, row.UninstallerKind);
        Assert.AreEqual(vendorCommand, Scan(row, false).QuietUninstallString);
    }

    [TestMethod]
    [TestCategory("BCU-99")]
    [DataRow(false)]
    [DataRow(true)]
    public void ReplacingAFolderFallbackDropsBothHelperCommands(bool quietOnly)
    {
        var folder = _root.CreateSubdirectory("folder").FullName;
        var app = Scan(new() { DisplayName = "Fixture", InstallLocation = folder });
        Assert.AreEqual(UninstallerType.SimpleDelete, app.UninstallerKind);
        Assert.IsTrue(app.QuietUninstallPossible);
        Assert.IsTrue(app.CanUseQuietCommand(false));
        var command = Marker("folder");
        if (quietOnly) app.QuietUninstallString = command + " /vendor";
        else app.UninstallString = command;
        Assert.AreEqual(UninstallerType.Unknown, app.UninstallerKind);
        if (quietOnly) Assert.IsNull(app.UninstallString);
        else Assert.IsNull(app.QuietUninstallString);

        var updated = Scan(app);
        Assert.AreEqual(UninstallerType.InnoSetup, updated.UninstallerKind);
        Assert.AreEqual(folder, updated.ConfirmedInstallLocation);
        Assert.AreEqual(!quietOnly, updated.CanUninstallInteractively);
        var start = UninstallManager.CreateStartInfo(updated, true, _root.FullName);
        Assert.AreEqual(command.Trim('"'), start.FileName);
        Assert.AreEqual(quietOnly ? "/vendor" : "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART", start.Arguments);
        Assert.IsEmpty(start.ArgumentList);
    }

    [TestMethod, TestCategory("BCU-99")]
    public void RemovedSourceCannotLeaveItsCommandOnTheRemainingApplication()
    {
        var directory = _root.CreateSubdirectory("shared").FullName;
        var first = new ApplicationUninstallerEntry { DisplayName = "Product", InstallLocation = directory };
        var second = new ApplicationUninstallerEntry
        {
            DisplayName = first.DisplayName, InstallLocation = directory, UninstallString = Marker("shared"), RatingId = "secondary"
        };
        var merged = ApplicationUninstallerFactory.GetUninstallerEntries(_ => { }, new ApplicationDiscoveryOptions
        {
            LoadIcons = false, ScanRegistry = false, ScanDrives = false, StartupSources = []
        }, [new Source(first), new Source(second)], e => throw e).Single();
        Assert.AreEqual(second.UninstallString, merged.UninstallString);
        Assert.IsNull(first.UninstallString);
        var remaining = Scan(first);
        Assert.AreNotEqual(second.UninstallString, remaining.UninstallString);
        Assert.AreNotEqual(second.GetCacheId(), remaining.GetCacheId());
        Assert.AreEqual(second.UninstallString, merged.UninstallString);
    }

    [TestMethod]
    [TestCategory("BCU-99")]
    public void AllInferredKindsExpireWithTheirCommand()
    {
        var app = Scan(new() { DisplayName = "Fixture", UninstallString = "powershell.exe -NoProfile" });
        Assert.AreEqual(UninstallerType.PowerShell, app.UninstallerKind);
        app.UninstallString = Marker("new");
        app = Scan(app);
        Assert.AreEqual(UninstallerType.InnoSetup, app.UninstallerKind);
        Assert.IsTrue(app.HasGeneratedQuietCommand);
    }

    [TestMethod]
    [TestCategory("BCU-104")]
    [DataRow(true)]
    [DataRow(false)]
    public void UnchangedCommandRechecksInstallerEvidenceButKeepsVendorText(bool vendor)
    {
        var command = Marker("one");
        var app = Scan(new() { DisplayName = "Fixture", UninstallString = command });
        Assert.IsTrue(app.HasGeneratedQuietCommand);
        var quiet = app.QuietUninstallString;
        if (vendor) app.QuietUninstallString = quiet;
        var marker = Path.ChangeExtension(command.Trim('"'), ".dat");
        File.Delete(marker);
        app = Scan(app);
        Assert.AreEqual(UninstallerType.Unknown, app.UninstallerKind);
        Assert.IsFalse(app.HasGeneratedQuietCommand);
        Assert.AreEqual(vendor ? quiet : null, app.QuietUninstallString);
        Assert.AreEqual(vendor, app.QuietUninstallPossible);
        Assert.IsNull(app.InstallLocation);
        File.WriteAllText(marker, "");
        app = Scan(app);
        Assert.AreEqual(UninstallerType.InnoSetup, app.UninstallerKind);
        Assert.AreEqual(!vendor, app.HasGeneratedQuietCommand);
    }

    [TestMethod]
    [TestCategory("BCU-111")]
    [DataRow(true)]
    [DataRow(false)]
    public void QuietOnlyReplacementRecomputesOnlyInferredLocations(bool confirmed)
    {
        var first = Marker("one");
        var second = Marker("two");
        var original = Path.GetDirectoryName(first.Trim('"'));
        var app = Scan(new() { DisplayName = "Fixture", QuietUninstallString = first,
            InstallLocation = confirmed ? original : null });
        Assert.AreEqual(original, app.InstallLocation);
        app.QuietUninstallString = second;
        Assert.AreEqual(confirmed ? original : null, app.InstallLocation);
        app = Scan(app);
        Assert.AreEqual(confirmed ? original : Path.GetDirectoryName(second.Trim('"')), app.InstallLocation);
        Assert.AreEqual(confirmed ? original : null, app.ConfirmedInstallLocation);
        Assert.IsFalse(app.CanUninstallInteractively);
        Assert.AreEqual(second.Trim('"'), UninstallManager.CreateStartInfo(app, true, _root.FullName).FileName);
    }

    [TestMethod]
    [TestCategory("BCU-111")]
    public void MergedQuietOnlyCommandKeepsLocationOriginSeparateFromAnIndependentHint()
    {
        var source = Scan(new() { QuietUninstallString = Marker("original"), DisplayName = "Fixture" });
        var merged = new ApplicationUninstallerEntry();
        ApplicationEntryMerger.CopyMissingInformation(merged, source);
        Assert.AreEqual(source.InstallLocation, merged.InstallLocation);
        merged.QuietUninstallString = Marker("new");
        Assert.IsNull(merged.InstallLocation);

        source.InferInstallLocation(source.InstallLocation);
        source.QuietUninstallString = merged.QuietUninstallString;
        Assert.AreEqual(Path.Combine(_root.FullName, "original"), source.InstallLocation);
        Assert.IsNull(source.ConfirmedInstallLocation);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CacheLookupUsesTheFinalInferredLocation(bool matchingCache)
    {
        var command = Marker("current");
        var location = Path.GetDirectoryName(command.Trim('"'));
        var cache = new ApplicationUninstallerFactoryCache(Path.Combine(_root.FullName, "inventory.json"));
        var stored = new ApplicationUninstallerEntry
        {
            CacheIdOverride = "fixture", InstallLocation = matchingCache ? location : null,
            EstimatedSize = new FileSize(321)
        };
        cache.Save([stored]);
        var source = new ApplicationUninstallerEntry
        {
            CacheIdOverride = stored.CacheIdOverride, DisplayName = "Fixture", UninstallString = command
        };
        var result = ApplicationUninstallerFactory.GetUninstallerEntries(_ => { }, new ApplicationDiscoveryOptions
        {
            AppInfoCache = cache, LoadIcons = false, ScanRegistry = false, ScanDrives = false, StartupSources = []
        }, [new Source(source)], error => throw error).Single();

        Assert.AreEqual(location, result.InstallLocation);
        Assert.AreEqual(matchingCache ? 321L : 0L, result.EstimatedSize.GetKbSize());
        var reloaded = new ApplicationUninstallerEntry { CacheIdOverride = stored.CacheIdOverride, InstallLocation = location };
        Assert.IsTrue(cache.TryApply(reloaded));
        Assert.AreEqual(result.EstimatedSize, reloaded.EstimatedSize);
    }

    [TestMethod]
    public void NormalizedVersionMatchesBeforeOptionalSizeMeasurement()
    {
        var command = Marker("installed", false);
        var location = Path.GetDirectoryName(command.Trim('"'))!;
        File.WriteAllBytes(Path.Combine(location, "data.bin"), new byte[16384]);
        var cache = new ApplicationUninstallerFactoryCache(Path.Combine(_root.FullName, "inventory.json"));
        cache.Save([new ApplicationUninstallerEntry
        {
            CacheIdOverride = "fixture", InstallLocation = location, DisplayVersion = "1.2",
            EstimatedSize = new FileSize(321)
        }]);
        var source = new ApplicationUninstallerEntry
        {
            CacheIdOverride = "fixture", DisplayName = "Fixture", InstallLocation = location,
            UninstallString = command, DisplayVersion = "1, 2"
        };
        var result = ApplicationUninstallerFactory.GetUninstallerEntries(_ => { }, new ApplicationDiscoveryOptions
        {
            AppInfoCache = cache, LoadIcons = false, ScanRegistry = false, ScanDrives = false,
            StartupSources = [], MeasureMissingSizes = true
        }, [new Source(source)], error => throw error).Single();
        Assert.AreEqual("1.2", result.DisplayVersion);
        Assert.AreEqual(321L, result.EstimatedSize.GetKbSize());
    }
}
