#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
        Scan(row, false);
        Assert.IsNull(row.QuietUninstallString);
        Scan(row);
        var vendorCommand = row.QuietUninstallString;
        Assert.IsNotNull(vendorCommand);
        row.QuietUninstallString = vendorCommand;
        row.UninstallString = Marker("b", false);
        Assert.IsFalse(row.HasGeneratedQuietCommand);
        Assert.AreEqual(UninstallerType.Nsis, row.UninstallerKind);
        Assert.AreEqual(vendorCommand, Scan(row, false).QuietUninstallString);
    }
}
