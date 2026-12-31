#nullable enable
using System;
using System.IO;
using System.Linq;
using Klocman;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Junk;
using UninstallTools.Junk.Containers;
using UninstallTools.Junk.Finders.Drive;

namespace BulkCrapUninstallerTests;

[TestClass]
[TestCategory("P3Regression")]
[TestCategory("BCU-66")]
public sealed class CacheBudgetTests
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("bcu-cache-budget-");

    [TestCleanup]
    public void Cleanup() => _root.Delete(true);

    private static ApplicationUninstallerEntry App(string name) => new()
    {
        DisplayName = name, Publisher = "Example", RegistryPath = new ReinstalledProduct().FullName, IsRegistered = true
    };

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void FirstExhaustionIsNotTreatedAsAnOptionalMissingPath(bool browser)
    {
        var app = App("ExamplePlayer");
        var budget = new ScanBudget(0);
        if (browser)
        {
            _root.CreateSubdirectory(@"Mozilla\Firefox\Profiles\Fixture");
            Assert.Throws<IOException>(() => VerifiedCache.Browser(app, "fixture", _root.FullName, _root.FullName, budget));
        }
        else
        {
            var profile = _root.CreateSubdirectory(app.DisplayName);
            File.WriteAllText(Path.Combine(profile.FullName, "fixture.txt"), "example");
            Assert.Throws<IOException>(() => VerifiedCache.Find(app, app.DisplayName, _root.FullName, false, budget));
        }
        Assert.IsTrue(budget.Exhausted);
        // The shared budget has already reported its failure for this batch.
        Assert.IsEmpty(VerifiedCache.Browser(app, "fixture", _root.FullName, _root.FullName, budget));
        Assert.IsEmpty(VerifiedCache.Find(app, app.DisplayName, _root.FullName, false, budget));
    }

    [TestMethod]
    public void OneWarningDisablesAutomaticCleanupAndANewScanGetsAFreshBudget()
    {
        var first = App("Audacity");
        var second = App("SumatraPDF");
        var audio = _root.CreateSubdirectory(first.DisplayName);
        File.WriteAllText(Path.Combine(audio.FullName, "audacity.cfg"), "fixture");
        File.WriteAllText(Path.Combine(audio.FullName, "pluginregistry.cfg"), "fixture");
        var log = Path.Combine(audio.FullName, "lastlog.txt");
        File.WriteAllText(log, "Audacity test");
        var pdf = _root.CreateSubdirectory(second.DisplayName);
        File.WriteAllText(Path.Combine(pdf.FullName, "SumatraPDF-settings.txt"), "fixture");
        var image = Path.Combine(pdf.CreateSubdirectory("sumatrapdfcache").FullName, new string('a', 32) + ".png");
        File.WriteAllBytes(image, [137, 80, 78, 71, 13, 10, 26, 10]);
        var low = true;
        var scanner = new ApplicationDataHints([first, second], [_root.FullName],
            () => low ? new ScanBudget(0) : ScanBudget.FileTree());
        var other = new ApplicationUninstallerEntry { DisplayName = "Other" };
        var inventory = new InventorySnapshot([other], true);
        CleanupReview Scan() => new(inventory, report =>
            JunkManager.ScanWith([first, second], [other], _ => { }, [scanner], report), afterUninstall: true);
        var partial = Scan();
        Assert.HasCount(1, partial.Warnings);
        Assert.IsInstanceOfType<IOException>(partial.Warnings[0]);
        Assert.IsEmpty(partial.AutomaticItems);
        Assert.IsFalse(partial.Candidates.OfType<FileSystemJunk>().Any(f => f.Source is VerifiedCache));
        low = false;
        var retry = Scan();
        Assert.IsEmpty(retry.Warnings);
        CollectionAssert.AreEquivalent(new[] { log, image }, retry.AutomaticItems.Select(i => i.GetDisplayName()).ToArray());
    }

    [TestMethod]
    public void AFileLockedByAnotherProgramRemainsAnOptionalMiss()
    {
        var app = App("Audacity");
        var folder = _root.CreateSubdirectory(app.DisplayName);
        File.WriteAllText(Path.Combine(folder.FullName, "audacity.cfg"), "fixture");
        File.WriteAllText(Path.Combine(folder.FullName, "pluginregistry.cfg"), "fixture");
        using var held = File.Create(Path.Combine(folder.FullName, "lastlog.txt"));
        var budget = ScanBudget.FileTree();
        Assert.IsEmpty(VerifiedCache.Find(app, app.DisplayName, _root.FullName, false, budget));
        Assert.IsFalse(budget.Exhausted);
    }
}
