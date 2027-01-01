#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Threading;
using BulkCrapUninstaller.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ModelList;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Factory.InfoAdders;
using UninstallTools.Uninstaller;

namespace BulkCrapUninstallerTests;

[STATestClass]
[TestCategory("P1Regression")]
public sealed class InteractiveCommandTests
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("bcu-commands-");

    [TestCleanup]
    public void Cleanup() => _root.Delete(true);

    private ApplicationUninstallerEntry Discover(bool editor, string? ordinary, string quiet)
    {
        var file = Path.Combine(_root.FullName, "inert.exe");
        File.WriteAllText(file, string.Empty);
        var app = new ApplicationUninstallerEntry
        {
            DisplayName = editor ? "Notepad++ (64-bit x64)" : "Example",
            Publisher = editor ? "Notepad++ Team" : "Example",
            UninstallerKind = UninstallerType.Nsis,
            QuietUninstallString = $"\"{file}\" {quiet}",
            UninstallString = ordinary == null ? null : $"\"{file}\" {ordinary}".Trim()
        };
        var rules = new InfoAdderManager(InfoAdderManager.CreateDefaultInfoAdders(true,
            CancellationToken.None, loadIcons: false));
        rules.AddMissingInformation(app, msiProducts: []);
        return app;
    }

    [TestMethod]
    public void QuietOnlyDiscoveryPreservesTheSourceAndRequiresAnExplicitQuietChoice()
    {
        var app = Discover(false, null, "/S");
        Assert.IsTrue(app.IsValid);
        Assert.IsNull(app.UninstallString);
        Assert.IsFalse(app.UninstallPossible);
        Assert.IsTrue(app.QuietUninstallPossible);
        Assert.AreEqual("/S", UninstallManager.CreateStartInfo(app, true, "").Arguments);
        Assert.Throws<NoWayToUninstallException>(() => UninstallManager.CreateStartInfo(app, false, ""));
        using var review = new UninstallConfirmation();
        review.SetEntries([app], false, false, true, false);
        Assert.IsEmpty(review.Selected);
        review.SetEntries([app], true, false, true, false);
        var list = review.Controls.OfType<ModelListView<UninstallConfirmation.Choice>>().Single();
        list.AllColumns[2].Toggle(review.Choices.Single());
        Assert.IsTrue(review.Selected.Single().IsSilentPossible);
    }

    [TestMethod]
    public void RestoringEligibilityStillRequiresReselectionAndKeepsTheOnlyApprovedMode()
    {
        var app = Discover(false, null, "/S");
        app.IsProtected = true;
        using var review = new UninstallConfirmation();
        review.SetEntries([app], true, true, true, false);
        Assert.IsTrue(review.Selected.Single().IsSilentPossible);
        review.SetEntries([app], true, false, false, false);
        Assert.IsEmpty(review.Selected);
        Assert.AreEqual(UninstallStatus.Protected, review.Choices.Single().Entry.CurrentStatus);

        review.SetEntries([app], true, true, false, false);
        Assert.IsEmpty(review.Selected);
        var list = review.Controls.OfType<ModelListView<UninstallConfirmation.Choice>>().Single();
        list.AllColumns[1].Toggle(review.Choices.Single());
        Assert.IsTrue(review.Selected.Single().IsSilentPossible);
        list.AllColumns[2].Toggle(review.Choices.Single());
        Assert.IsTrue(review.Selected.Single().IsSilentPossible);
        Assert.IsFalse(review.Selected.Single().CanRunInteractively);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("/S")]
    [DataRow("/S /extra")]
    public void ProfilePromptCannotBeBypassedByAQuietOnlyOrSilentOrdinaryCommand(string? ordinary)
    {
        var app = Discover(true, ordinary, "/S");
        Assert.IsFalse(app.QuietUninstallPossible);
        using var review = new UninstallConfirmation();
        foreach (var preferQuiet in new[] { false, true })
        {
            review.SetEntries([app], preferQuiet, false, true, false);
            Assert.IsEmpty(review.Selected);
            Assert.Throws<NoWayToUninstallException>(() => UninstallManager.CreateStartInfo(app, preferQuiet, ""));
        }
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("/quiet")]
    public void FailedQuietAttemptCannotRequeueTheSameCommandAsInteractive(string? ordinary)
    {
        var app = Discover(false, ordinary, "/quiet");
        var row = new BulkUninstallEntry(app, true, UninstallStatus.Failed);
        Assert.IsFalse(row.CanRunInteractively);
        Assert.IsFalse(row.TryQueueInteractive());
        Assert.AreEqual(UninstallStatus.Failed, row.CurrentStatus);
        Assert.IsTrue(row.IsSilentPossible);
        Assert.Throws<NoWayToUninstallException>(() => UninstallManager.CreateStartInfo(app, false, ""));
    }

    [TestMethod]
    public void EditorWithDistinctOrdinaryCommandAlwaysKeepsItsPrompt()
    {
        var app = Discover(true, "", "/S");
        Assert.IsTrue(app.IsValid);
        Assert.IsFalse(app.QuietUninstallPossible);
        using var review = new UninstallConfirmation();
        review.SetEntries([app], true, false, true, false);
        Assert.IsFalse(review.Selected.Single().IsSilentPossible);
        Assert.AreEqual("", UninstallManager.CreateStartInfo(app, true, "").Arguments);
    }

    [TestMethod]
    public void MsiCanBuildAnInteractiveCommandFromTheVerifiedProductCode()
    {
        var id = Guid.NewGuid();
        var app = new ApplicationUninstallerEntry
        {
            UninstallerKind = UninstallerType.Msiexec, BundleProviderKey = id,
            QuietUninstallString = $"msiexec.exe /X{id:B} /qn"
        };
        var row = new BulkUninstallEntry(app, true, UninstallStatus.Failed);
        Assert.IsTrue(row.TryQueueInteractive());
        var start = UninstallManager.CreateStartInfo(app, false, "");
        Assert.Contains($"/X{id:B}", start.ArgumentList);
        Assert.DoesNotContain("/qn", start.ArgumentList);
        Assert.DoesNotContain("/norestart", start.ArgumentList);
    }

    [TestMethod]
    public void MergePreservesAQuietOnlyActionWithoutInventingAnOrdinaryCommand()
    {
        var source = Discover(false, null, "/S");
        var target = new ApplicationUninstallerEntry();
        ApplicationEntryMerger.CopyMissingInformation(target, source);
        Assert.IsNull(target.UninstallString);
        Assert.AreEqual(source.QuietUninstallString, target.QuietUninstallString);
        Assert.AreEqual(source.UninstallerFullFilename, target.UninstallerFullFilename);
    }

    [TestMethod]
    public void DifferentPathQuotingDoesNotMakeASilentCommandInteractive()
    {
        var app = new ApplicationUninstallerEntry
        {
            UninstallString = @"C:\Example\remove.exe /S",
            QuietUninstallString = "  \"c:\\example\\remove.exe\"    /S  "
        };
        Assert.IsFalse(app.UninstallPossible);
        Assert.Throws<NoWayToUninstallException>(() => UninstallManager.CreateStartInfo(app, false, ""));
    }

    [TestMethod]
    [TestCategory("BCU-112")]
    [DataRow(@".\inert.exe", "/quiet", false)]
    [DataRow(@"sub\..\Inert.exe", "/quiet", false)]
    [DataRow(@"./inert.exe", "/QUIET", true)]
    [DataRow(@"other.exe", "/quiet", true)]
    public void InteractiveRetryComparesResolvedPathsAndExactArguments(string alternate, string arguments, bool distinct)
    {
        var app = Discover(false, "/quiet", "/quiet");
        File.WriteAllText(Path.Combine(_root.FullName, "other.exe"), string.Empty);
        app.QuietUninstallString = $"\"{Path.Combine(_root.FullName, alternate)}\" {arguments}";
        new InfoAdderManager([]).AddMissingInformation(app, msiProducts: []);
        Assert.IsTrue(app.QuietUninstallPossible);
        Assert.AreEqual(arguments, UninstallManager.CreateStartInfo(app, true, "").Arguments);
        var row = new BulkUninstallEntry(app, true, UninstallStatus.Failed);
        Assert.AreEqual(distinct, row.CanRetryInDifferentMode);
        Assert.AreEqual(distinct, row.TryQueueInteractive());
        Assert.AreEqual(distinct ? UninstallStatus.Waiting : UninstallStatus.Failed, row.CurrentStatus);
    }

    [TestMethod]
    [TestCategory("BCU-112")]
    public void SystemAliasAndItsExecutableAreOneMode()
    {
        var app = new ApplicationUninstallerEntry
        {
            UninstallString = "cmd /c example",
            QuietUninstallString = $"\"{Path.Combine(Environment.SystemDirectory, "cmd.exe")}\" /c example"
        };
        Assert.IsFalse(app.CanUninstallInteractively);
        Assert.IsTrue(app.QuietUninstallPossible);
    }

    [TestMethod]
    public void ASeparateInteractiveRetryUsesOnlyTheOrdinaryArguments()
    {
        var app = Discover(false, "/remove", "/quiet");
        var row = new BulkUninstallEntry(app, true, UninstallStatus.Failed);
        Assert.IsTrue(row.TryQueueInteractive());
        Assert.IsFalse(row.IsSilentPossible);
        var start = UninstallManager.CreateStartInfo(app, row.IsSilentPossible, "");
        Assert.AreEqual("/remove", start.Arguments);
    }
}
