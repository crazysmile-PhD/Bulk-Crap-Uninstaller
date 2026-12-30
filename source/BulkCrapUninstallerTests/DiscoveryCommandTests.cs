#nullable enable
using System;
using System.IO;
using System.Linq;
using BulkCrapUninstaller.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory.InfoAdders;
using UninstallTools.Uninstaller;

namespace BulkCrapUninstallerTests;

[STATestClass]
[TestCategory("P2Regression")]
[TestCategory("BCU-24")]
public sealed class DiscoveryCommandTests
{
    [TestMethod]
    [DataRow("ExampleUninstaller.exe", false, false)]
    [DataRow("ExampleUninstaller.exe", true, false)]
    [DataRow(@".\uninstall.exe", false, false)]
    [DataRow(@"C:uninstall.exe", false, false)]
    [DataRow("   ", false, false)]
    [DataRow("cmd.exe /c", false, true)]
    [DataRow("RUNDLL32", false, true)]
    [DataRow("PowerShell.exe", false, true)]
    public void DiscoveryAndReviewAgreeWithCommandPreparation(string command, bool quiet, bool valid)
    {
        var app = new ApplicationUninstallerEntry { DisplayName = "fixture", IsRegistered = true };
        if (quiet) app.QuietUninstallString = command;
        else app.UninstallString = command;
        var discovery = new InfoAdderManager(InfoAdderManager.CreateDefaultInfoAdders(false, default, loadIcons: false));
        discovery.AddMissingInformation(app, msiProducts: []);
        Assert.AreEqual(valid, app.IsValid);
        using var review = new UninstallConfirmation();
        review.SetEntries([app], quiet, false, true, false);
        Assert.AreEqual(valid, review.Selected.Any());
        if (valid) Assert.IsTrue(Path.IsPathFullyQualified(UninstallManager.CreateStartInfo(app, quiet, "").FileName));
        else Assert.Throws<NoWayToUninstallException>(() => UninstallManager.CreateStartInfo(app, quiet, ""));
    }

    [TestMethod]
    public void OrdinaryExecutablesStillRequireAnExistingFullyQualifiedFile()
    {
        var folder = Directory.CreateTempSubdirectory("bcu-command-");
        try
        {
            var file = Path.Combine(folder.FullName, "fake uninstaller.exe");
            var app = new ApplicationUninstallerEntry { UninstallString = $"\"{file}\" /example" };
            var manager = new InfoAdderManager([]);
            manager.AddMissingInformation(app, msiProducts: []);
            Assert.IsFalse(app.IsValid);
            File.WriteAllText(file, string.Empty);
            manager.AddMissingInformation(app, msiProducts: []);
            Assert.IsTrue(app.IsValid);
            Assert.AreEqual(file, UninstallManager.CreateStartInfo(app, false, "").FileName);
        }
        finally { folder.Delete(true); }
    }

    [TestMethod]
    public void AGeneratedMsiCommandUsesAnInstalledProductIdentity()
    {
        var id = Guid.NewGuid();
        var app = new ApplicationUninstallerEntry { BundleProviderKey = id, UninstallerKind = UninstallerType.Msiexec };
        var manager = new InfoAdderManager([]);
        manager.AddMissingInformation(app, msiProducts: [id]);
        Assert.IsTrue(app.IsValid);
        StringAssert.EndsWith(UninstallManager.CreateStartInfo(app, false, "").FileName,
            "msiexec.exe", StringComparison.OrdinalIgnoreCase);
        manager.AddMissingInformation(app, msiProducts: []);
        Assert.IsFalse(app.IsValid);
    }

    [TestMethod]
    [DataRow("cmd.exe /c", "relative.exe /q", true, false)]
    [DataRow("relative.exe", "cmd.exe /q", false, true)]
    [DataRow("relative.exe", "missing.exe /q", false, false)]
    [DataRow("cmd.exe /c", "cmd.exe /q", true, true)]
    public void ReviewOnlyOffersModesWithAResolvableCommand(string normal, string quiet,
        bool canRunInteractive, bool canRunQuiet)
    {
        var app = new ApplicationUninstallerEntry { UninstallString = normal, QuietUninstallString = quiet };
        var manager = new InfoAdderManager([]);
        manager.AddMissingInformation(app, msiProducts: []);
        Assert.AreEqual(canRunInteractive || canRunQuiet, app.IsValid);
        Assert.AreEqual(canRunInteractive, app.CanUninstallInteractively);
        Assert.AreEqual(canRunQuiet, app.QuietUninstallPossible);
        using var review = new UninstallConfirmation();
        review.SetEntries([app], false, false, true, false);
        Assert.AreEqual(canRunInteractive, review.Selected.Any());
        review.SetEntries([app], true, false, true, false);
        Assert.AreEqual(canRunQuiet, review.Choices.Single().CanUseQuiet);
        foreach (var row in review.Selected)
        {
            Assert.AreEqual(canRunQuiet, row.IsSilentPossible);
            Assert.IsTrue(Path.IsPathFullyQualified(UninstallManager.CreateStartInfo(app, row.IsSilentPossible, "").FileName));
        }
        Assert.AreEqual(normal, app.UninstallString);
        Assert.AreEqual(quiet, app.QuietUninstallString);
    }

    [TestMethod]
    public void FixingARejectedModeAllowsItOnRediscovery()
    {
        var app = new ApplicationUninstallerEntry { UninstallString = "relative.exe", QuietUninstallString = "bad.exe" };
        var manager = new InfoAdderManager([]);
        manager.AddMissingInformation(app, msiProducts: []);
        Assert.IsFalse(app.IsValid);
        app.UninstallString = "cmd.exe /c";
        app.QuietUninstallString = "cmd.exe /q";
        manager.AddMissingInformation(app, msiProducts: []);
        Assert.IsTrue(app.IsValid);
        Assert.IsTrue(app.CanUninstallInteractively);
        Assert.IsTrue(app.QuietUninstallPossible);
    }

    [TestMethod]
    public void AnInstalledMsiDoesNotAuthorizeAQuietCommandForAnotherProduct()
    {
        var id = Guid.NewGuid();
        var app = new ApplicationUninstallerEntry
        {
            UninstallerKind = UninstallerType.Msiexec,
            BundleProviderKey = id,
            UninstallString = $"msiexec.exe /x {id:B}",
            QuietUninstallString = $"msiexec.exe /x {Guid.NewGuid():B} /quiet"
        };
        new InfoAdderManager([]).AddMissingInformation(app, msiProducts: [id]);
        Assert.IsTrue(app.IsValid);
        Assert.IsTrue(app.CanUninstallInteractively);
        Assert.IsFalse(app.QuietUninstallPossible);
    }
}
