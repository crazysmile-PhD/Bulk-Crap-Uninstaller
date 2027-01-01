#nullable enable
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
using UninstallTools.Properties;

namespace BulkCrapUninstallerTests;

[TestClass]
[TestCategory("ReauditRegression")]
[TestCategory("BCU-19")]
public sealed class RegistryEvidenceTimingTests
{
    private readonly string _path = $@"Software\BCU.Evidence.{Guid.NewGuid():N}";
    private readonly ApplicationUninstallerEntry _app = new() { DisplayName = "SampleEditor", InstallLocation = @"C:\Apps\Sample" };

    [TestCleanup]
    public void Cleanup() => Registry.CurrentUser.DeleteSubKeyTree(_path, false);

    private RegistryKey Create(string suffix = "") =>
        Registry.CurrentUser.CreateSubKey(_path + @"\SampleEditor" + suffix, true, RegistryOptions.Volatile);

    private CleanupReview Review(InventorySnapshot source, Action? atEnd = null) =>
        new(source, report => JunkManager.ScanWith([_app], [_app], progress =>
        {
            if (progress.Message == Localisation.Junk_Progress_Finishing) atEnd?.Invoke();
        }, [new SoftwareRegKeyScanner([@"HKEY_CURRENT_USER\" + _path])], report));

    [TestMethod]
    [DataRow("", "InstallLocation")]
    [DataRow(@"\Components", "InstallPath")]
    [DataRow(@"\Components\Plugin\A", "InstallDir")]
    [DataRow(@"\Classes\Excluded", "QuietUninstallString")]
    public void LateEvidenceCannotInheritTheEarlierRecommendation(string suffix, string field)
    {
        using var parent = Create();
        parent.SetValue("InstallDir", _app.InstallLocation!);
        var snapshot = new InventorySnapshot([_app], true);
        var review = Review(snapshot, () =>
        {
            using var changed = Create(suffix);
            changed.SetValue(field, field == "QuietUninstallString" ? @"C:\Other\remove.exe" : @"C:\Other");
        });

        Assert.IsNotEmpty(review.Warnings);
        Assert.IsFalse(review.Candidates.Single().Confidence.Recommended);
        Assert.IsEmpty(CleanupSelection.Recommended(review.Candidates));
        Assert.IsFalse(review.TryBeginRemoval(snapshot, review.Candidates, () => Assert.Fail()));

        var fresh = Review(snapshot);
        Assert.IsEmpty(fresh.Warnings);
        Assert.IsFalse(fresh.Candidates.Single().Confidence.Recommended);
    }

    [TestMethod]
    public void MovingTheOnlyDirectEvidenceBelowTheKeyInvalidatesTheScore()
    {
        using var parent = Create();
        using var nested = Create(@"\Classes\Excluded");
        parent.SetValue("InstallDir", _app.InstallLocation!);
        var snapshot = new InventorySnapshot([_app], true);
        var review = Review(snapshot, () =>
        {
            parent.DeleteValue("InstallDir");
            nested.SetValue("InstallDir", _app.InstallLocation!);
        });
        Assert.IsNotEmpty(review.Warnings);
        Assert.IsEmpty(CleanupSelection.Recommended(review.Candidates));
    }

    [TestMethod]
    public void RecheckWhenAcceptingAndBeforeProcessingTheSelection()
    {
        using var parent = Create();
        using var nested = Create(@"\Components\Plugin\A");
        parent.SetValue("InstallDir", _app.InstallLocation!);
        var snapshot = new InventorySnapshot([_app], true);
        var pending = Review(snapshot);
        var approved = Review(snapshot);
        var candidate = Assert.IsInstanceOfType<RegistryKeyJunk>(approved.Candidates.Single());
        Assert.IsTrue(candidate.Confidence.Recommended);
        Assert.IsTrue(approved.TryBeginRemoval(snapshot, [candidate], () => { }));

        nested.SetValue("InstallLocation", @"C:\Other");
        Assert.IsFalse(pending.TryBeginRemoval(snapshot, pending.Candidates, () => Assert.Fail()));
        Assert.Throws<IOException>(() => approved.Process(candidate));
        Assert.IsTrue(candidate.RegKeyExists());
    }
}
