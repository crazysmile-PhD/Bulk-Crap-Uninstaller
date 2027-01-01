#nullable enable
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using BulkCrapUninstaller.Forms;
using BulkCrapUninstaller.Functions.ApplicationList;
using BulkCrapUninstaller.Properties;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ModelList;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Factory.InfoAdders;
using UninstallTools.Uninstaller;

namespace BulkCrapUninstallerTests;

[STATestClass]
[TestCategory("ReauditRegression")]
[TestCategory("BCU-71")]
public sealed class GeneratedQuietPolicyTests
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("bcu-quiet-policy-");

    [TestCleanup]
    public void Cleanup() => _root.Delete(true);

    private ApplicationUninstallerEntry Discover(bool nsis, bool generate, string? vendorCommand = null)
    {
        var file = Path.Combine(_root.FullName, nsis ? "uninstall.exe" : "unins000.exe");
        File.WriteAllText(file, string.Empty);
        if (!nsis) File.WriteAllText(Path.ChangeExtension(file, ".dat"), string.Empty);
        var app = new ApplicationUninstallerEntry
        {
            DisplayName = "Fixture", UninstallString = $"\"{file}\"", QuietUninstallString = vendorCommand,
            UninstallerKind = nsis ? UninstallerType.Nsis : UninstallerType.Unknown
        };
        var pipeline = new InfoAdderManager(InfoAdderManager.CreateDefaultInfoAdders(generate,
            CancellationToken.None, loadIcons: false));
        pipeline.AddMissingInformation(app, msiProducts: []);
        Assert.IsTrue(app.IsValid);
        Assert.AreEqual(nsis ? UninstallerType.Nsis : UninstallerType.InnoSetup, app.UninstallerKind);
        return app;
    }

    [TestMethod]
    [DataRow(true, true)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(false, false)]
    public void ChangingGenerationInvalidatesDiscoveryButOnlyRevokesGeneratedCommands(bool nsis, bool vendor)
    {
        var settings = new Settings
        {
            ScanRegistry = true, ScanChocolatey = false, ScanScoop = false, ScanOculus = false,
            ScanSteam = false, ScanStoreApps = false, ScanWinFeatures = false, GenerateQuietCommands = true
        };
        var generated = Discover(nsis, true);
        Assert.IsTrue(generated.QuietUninstallPossible);
        var supplied = vendor ? generated.QuietUninstallString : null;
        var existing = vendor ? Discover(nsis, true, supplied) : generated;
        InventorySnapshot Scan(ApplicationUninstallerEntry app) =>
            InventorySnapshot.Discover(DesktopDiscoverySettings.Capture(settings, null), _root.FullName, _ => [app]);
        bool Current(InventorySnapshot scan) => scan.Matches(DesktopDiscoverySettings.Capture(settings, null));
        var original = Scan(existing);
        Assert.IsTrue(Current(original));

        using var wizard = new BeginUninstallTaskWizard(null, _ => Assert.Fail(), settings) { Opacity = 0 };
        wizard.Initialize([existing], [existing], true);
        wizard.Show();
        var tabs = wizard.Controls.OfType<TabControl>().Single();
        var review = tabs.TabPages[0].Controls.OfType<UninstallConfirmation>().Single();
        Assert.IsTrue(review.Selected.Single().IsSilentPossible);
        tabs.SelectedIndex = 2;
        var generate = (CheckBox)wizard.Controls.Find("checkBoxGenerate", true).Single();
        generate.Checked = false;
        Assert.IsFalse(settings.GenerateQuietCommands);
        Assert.IsFalse(Current(original));
        Assert.AreEqual(vendor, review.Selected.Single().IsSilentPossible);
        tabs.SelectedIndex = 0;
        var choice = review.Choices.Single();
        Assert.AreEqual(vendor, choice.CanUseQuiet);
        if (!vendor)
        {
            var list = review.Controls.OfType<ModelListView<UninstallConfirmation.Choice>>().Single();
            list.AllColumns[2].Toggle(choice);
        }
        var selected = review.Selected.Single();
        Assert.AreEqual(vendor, selected.IsSilentPossible);
        var info = UninstallManager.CreateStartInfo(existing, selected.IsSilentPossible, "");
        Assert.AreEqual(vendor, info.Arguments.Length > 0);

        var fresh = Discover(nsis, settings.GenerateQuietCommands, supplied);
        Assert.AreEqual(vendor, fresh.QuietUninstallPossible);
        var disabled = Scan(fresh);
        Assert.IsTrue(Current(disabled));
        tabs.SelectedIndex = 2;
        generate.Checked = true;
        tabs.SelectedIndex = 0;
        Assert.IsTrue(settings.GenerateQuietCommands);
        Assert.IsFalse(Current(disabled));
        Assert.AreEqual(vendor, review.Selected.Single().IsSilentPossible);
        Assert.IsTrue(Discover(nsis, settings.GenerateQuietCommands, supplied).QuietUninstallPossible);
        wizard.Close();
    }

    [TestMethod]
    public void MergedCommandsKeepTheirOriginUntilReplacedByAnExplicitCommand()
    {
        var generated = Discover(true, true);
        var target = new ApplicationUninstallerEntry { DisplayName = "Target", IsValid = true };
        ApplicationEntryMerger.CopyMissingInformation(target, generated);
        using var review = new UninstallConfirmation();
        review.SetEntries([target], true, false, true, false, allowGeneratedQuiet: false);
        Assert.IsFalse(review.Choices.Single().CanUseQuiet);
        Assert.IsFalse(review.Selected.Single().IsSilentPossible);
        Assert.IsTrue(target.QuietUninstallPossible);
        target.QuietUninstallString = generated.QuietUninstallString;
        review.SetEntries([target], true, false, true, false, allowGeneratedQuiet: false);
        Assert.IsTrue(review.Selected.Single().IsSilentPossible);
    }
}
