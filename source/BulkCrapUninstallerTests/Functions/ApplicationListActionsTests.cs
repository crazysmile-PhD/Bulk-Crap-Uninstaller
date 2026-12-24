using System;
using System.Collections.Generic;
using System.Linq;
using BulkCrapUninstaller.Functions.ApplicationList;
using BulkCrapUninstaller.Properties;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;

namespace BulkCrapUninstallerTests.Functions;

[TestClass]
public class ApplicationListActionsTests
{
    [TestMethod]
    public void EachPresetOverwritesAllEightSwitchesInBindingOrder()
    {
        var names = new[]
        {
            nameof(Settings.AdvancedDisplayOrphans), nameof(Settings.FilterHideMicrosoft),
            nameof(Settings.FilterShowSystemComponents), nameof(Settings.FilterShowProtected),
            nameof(Settings.FilterShowUpdates), nameof(Settings.FilterShowWinFeatures),
            nameof(Settings.FilterShowStoreApps), nameof(Settings.FilterShowTweaks)
        };

        static bool[] Read(Settings s) =>
        [
            s.AdvancedDisplayOrphans, s.FilterHideMicrosoft, s.FilterShowSystemComponents,
            s.FilterShowProtected, s.FilterShowUpdates, s.FilterShowWinFeatures, s.FilterShowStoreApps, s.FilterShowTweaks
        ];

        void Check(ListFilterPreset preset, params bool[] expected)
        {
            var settings = new Settings();
            for (var i = 0; i < names.Length; i++)
                settings[names[i]] = !expected[i];
            var changes = new List<string>();
            settings.PropertyChanged += (_, e) => changes.Add(e.PropertyName!);
            preset.ApplyTo(settings);
            CollectionAssert.AreEqual(expected, Read(settings));
            CollectionAssert.AreEqual(names, changes);
        }

        Check(ListFilterPreset.Basic, false, true, false, false, false, false, true, false);
        Check(ListFilterPreset.Advanced, true, true, false, false, false, false, true, true);
        Check(ListFilterPreset.SystemComponents, false, false, true, false, false, true, true, true);
        Check(ListFilterPreset.Everything, true, false, true, true, true, true, true, true);
    }

    [TestMethod]
    public void CategorySummaryReadsEachRowOnceAndResetsOnRefresh()
    {
        var passes = 0;
        IEnumerable<ApplicationUninstallerEntry> Inventory()
        {
            passes++;
            yield return new ApplicationUninstallerEntry
            {
                IsValid = true, UninstallerKind = UninstallerType.StoreApp, IsProtected = true, IsUpdate = true
            };
            yield return new ApplicationUninstallerEntry
            {
                UninstallerKind = UninstallerType.WindowsFeature, IsOrphaned = true,
                SystemComponent = true, RatingId = "Tweak-sample"
            };
        }

        var all = new ApplicationCategories(Inventory());
        Assert.AreEqual(1, passes);
        Assert.IsTrue(all.StoreApps && all.WindowsFeatures && all.Protected && all.Updates);
        Assert.IsTrue(all.Orphans && all.SystemComponents && all.Invalid && all.Tweaks);
        Assert.AreEqual(default(ApplicationCategories), new ApplicationCategories([]));
        Assert.AreEqual(default(ApplicationCategories),
            new ApplicationCategories([new ApplicationUninstallerEntry { IsValid = true }]));
    }

    [TestMethod]
    public void CommandsFromAnInvalidRowCannotBorrowValidityFromAnotherRow()
    {
        var invalid = new ApplicationUninstallerEntry
        {
            IsValid = false, UninstallString = "remove.exe", QuietUninstallString = "remove.exe /quiet"
        };
        var actions = new SelectionActions([invalid, new ApplicationUninstallerEntry { IsValid = true }]);
        Assert.IsFalse(actions.Uninstall);
        Assert.IsFalse(actions.QuietUninstall);
        Assert.IsTrue(actions.CopyCommand);
        Assert.IsTrue(actions.ManualUninstall);
        invalid.IsValid = true;
        var valid = new SelectionActions([invalid]);
        Assert.IsTrue(valid.Uninstall);
        Assert.IsTrue(valid.QuietUninstall);
    }

    [TestMethod]
    public void ProductCodeAndExecutablesRespectSingleSelection()
    {
        var msi = new ApplicationUninstallerEntry
        {
            IsValid = true, UninstallerKind = UninstallerType.Msiexec, BundleProviderKey = Guid.NewGuid(),
            UninstallerFullFilename = @"C:\Example\remove.exe",
            SortedExecutables = [@"C:\Example\remove.exe", @"C:\Example\editor.exe"]
        };
        var single = new SelectionActions([msi]);
        Assert.IsTrue(single.UseMsiExec && single.CopyProductCode && single.QuietUninstall);
        Assert.IsFalse(single.Uninstall);
        CollectionAssert.AreEqual(new[] { @"C:\Example\editor.exe", @"C:\Example\remove.exe" },
            single.Executables.ToArray());
        var many = new SelectionActions([msi, new ApplicationUninstallerEntry()]);
        Assert.IsTrue(many.CopyProductCode);
        Assert.IsFalse(many.UseMsiExec);
        Assert.IsEmpty(many.Executables);
    }

    [TestMethod]
    public void SourceAndWebsiteAloneDoNotEnableManualRemoval()
    {
        var source = new ApplicationUninstallerEntry { InstallSource = @"C:\Media", AboutUrl = "https://example.org" };
        var actions = new SelectionActions([source]);
        Assert.IsTrue(actions.OpenSource && actions.OpenInExplorer && actions.OpenWebsite);
        Assert.IsFalse(actions.OpenInstallLocation || actions.OpenUninstallerLocation || actions.ManualUninstall);
        Assert.IsTrue(new SelectionActions([new ApplicationUninstallerEntry { IsRegistered = true }]).ManualUninstall);
        Assert.IsTrue(new SelectionActions([new ApplicationUninstallerEntry { InstallLocation = @"C:\App" }]).ManualUninstall);
        Assert.IsTrue(new SelectionActions([new ApplicationUninstallerEntry { UninstallerLocation = @"C:\App" }]).ManualUninstall);
    }
}
