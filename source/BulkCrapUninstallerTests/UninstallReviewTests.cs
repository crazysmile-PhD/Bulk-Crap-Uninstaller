#nullable enable
using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using BulkCrapUninstaller.Forms;
using BulkCrapUninstaller.Functions;
using Klocman.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ModelList;
using UninstallTools;
using UninstallTools.Junk.Confidence;
using UninstallTools.Junk.Containers;
using UninstallTools.Uninstaller;

namespace BulkCrapUninstallerTests;

[STATestClass]
public sealed class UninstallReviewTests
{
    private static ApplicationUninstallerEntry App(string name, bool quiet = false) => new()
    {
        DisplayName = name, InstallLocation = @"C:\Example\" + name, IsValid = true,
        UninstallString = name + ".exe", EstimatedSize = new FileSize(131072),
        QuietUninstallString = quiet ? name + ".exe /q" : string.Empty
    };

    [TestMethod]
    public void WaitingForOpenAppsNeverTreatsAReusedPidAsTheOriginalApp()
    {
        using var process = Process.GetCurrentProcess();
        var current = RunningApplications.Instance.Capture(process);
        var stale = current with { Started = current.Started.AddSeconds(-1) };
        Assert.IsTrue(current.IsRunning());
        Assert.IsFalse(stale.IsRunning());
        Assert.IsTrue(RunningApplications.Confirm(null, [stale]));
        var page = RunningApplications.CreatePage([current]);
        Assert.Contains(current.Name, page.Text ?? string.Empty);
        Assert.AreSame(page.Buttons[1], page.DefaultButton);
        Assert.IsTrue(page.AllowCancel);
        Assert.HasCount(2, page.Buttons);
        Assert.IsFalse(process.HasExited);
        Assert.ThrowsExactly<OperationCanceledException>(() =>
            RunningApplications.Find(["Example"], false, new CancellationToken(true)));
    }

    [TestMethod]
    public void ReturningToReviewKeepsOrderExclusionsAndQuietChoices()
    {
        using var review = new UninstallConfirmation();
        var first = App("Editor", true);
        var second = App("Player");
        var third = App("Tools");
        review.SetEntries([first, second], false, false, true, false);
        var list = review.Controls.OfType<ModelListView<UninstallConfirmation.Choice>>().Single();
        list.AllColumns[2].Toggle(review.Choices[0]);
        list.AllColumns[1].Toggle(review.Choices[1]);
        list.Rows.Move([review.Choices[1]], 0);
        review.SetEntries([first, second, third, first], false, false, false, false);
        Assert.AreSame(second, review.Choices[0].Entry.UninstallerEntry);
        Assert.IsFalse(review.Choices[0].Enabled);
        Assert.IsTrue(review.Choices[1].Entry.IsSilentPossible);
        Assert.HasCount(3, review.Choices);
        Assert.HasCount(2, review.Selected.ToList());
        review.SetEntries([first, second], false, false, false, true);
        Assert.AreSame(first, review.Selected.Single().UninstallerEntry);
    }

    [TestMethod]
    public void InvalidProtectedAndUnsupportedQuietOptionsCannotBeActivated()
    {
        using var review = new UninstallConfirmation();
        var broken = App("Invalid");
        broken.IsValid = false;
        var guarded = App("Guarded");
        guarded.IsProtected = true;
        var normal = App("Normal");
        review.SetEntries([broken, guarded, normal], true, false, true, false);
        var list = review.Controls.OfType<ModelListView<UninstallConfirmation.Choice>>().Single();
        list.AllColumns[1].Toggle(review.Choices[0]);
        list.AllColumns[1].Toggle(review.Choices[1]);
        list.AllColumns[2].Toggle(review.Choices[2]);
        Assert.AreEqual(UninstallStatus.Invalid, review.Choices[0].Entry.CurrentStatus);
        Assert.AreEqual(UninstallStatus.Protected, review.Choices[1].Entry.CurrentStatus);
        Assert.IsFalse(review.Selected.Single().IsSilentPossible);
        review.SetEntries([broken, guarded, normal], true, true, false, false);
        Assert.AreSame(normal, review.Selected.Single().UninstallerEntry);
    }

    [TestMethod]
    public void RelatedItemsAreOptionalAndNeverIncludeSystemOrProtectedEntries()
    {
        var chosen = App("Editor");
        var candidate = App("Editor components");
        candidate.InstallLocation = chosen.InstallLocation;
        var guarded = App("Protected");
        guarded.InstallLocation = chosen.InstallLocation;
        guarded.IsProtected = true;
        var system = App("System");
        system.InstallLocation = chosen.InstallLocation;
        system.SystemComponent = true;
        var broken = App("Broken");
        broken.InstallLocation = chosen.InstallLocation;
        broken.IsValid = false;
        var matches = RelatedUninstallerAdder.Find([chosen], [chosen, system, candidate, guarded, broken, candidate], CancellationToken.None);
        Assert.AreSame(candidate, matches.Single().Entry);
        using var related = new RelatedUninstallerAdder();
        related.LoadCandidates(matches);
        Assert.IsEmpty(related.Selected.ToList());
    }

    [TestMethod]
    public void RestoreRefusalAbortsBeforeSideEffectsAndSimulationCannotRunCommands()
    {
        var real = new UninstallOptions(false, true, true);
        Assert.IsFalse(real.CanBegin(() => false));
        Assert.IsTrue(real.CanBegin(() => true));
        var noRestore = real with { RestoreRequested = false };
        Assert.IsTrue(noRestore.CanBegin(() => throw new AssertFailedException()));
        var simulate = real with { Simulate = true };
        Assert.IsTrue(simulate.CanBegin(() => throw new AssertFailedException()));
        Assert.IsFalse(simulate.RunCommands);
        Assert.IsTrue(real.RunCommands);
    }

    [TestMethod]
    public void AutomaticCleanupNeverAddsAnUnverifiedKeyInMixedResults()
    {
        var app = App("Editor");
        var owned = new RegistryKeyJunk(@"HKCU\Software\Classes\ExampleEditor", app, null);
        var other = new RegistryKeyJunk(@"HKCU\Software\Example", app, null);
        other.Confidence.Add(ConfidenceRecords.ExplicitConnection);
        var file = new FileSystemJunk(new FileInfo(Path.Combine(AppContext.BaseDirectory, "BCUninstaller.exe")), app, null);
        IJunkResult[] verified = [owned, file];
        IJunkResult[] candidates = [owned, other, file];
        Assert.IsNull(AppUninstaller.DefaultCleanupSelection(verified, candidates, true, true));
        Assert.IsNull(AppUninstaller.DefaultCleanupSelection(verified, candidates, false, true));
        Assert.IsNull(AppUninstaller.DefaultCleanupSelection(verified, candidates, true, false));
        CollectionAssert.AreEqual(verified, AppUninstaller.DefaultCleanupSelection(verified, verified, true, true));
        Assert.IsNull(AppUninstaller.DefaultCleanupSelection(verified, verified, false, true));
        Assert.IsNull(AppUninstaller.DefaultCleanupSelection(verified, verified, true, false));
        Assert.AreSame(owned, AppUninstaller.DefaultCleanupSelection([owned], [owned], false, true)!.Single());
        Assert.AreSame(file, AppUninstaller.DefaultCleanupSelection([file], [file], true, false)!.Single());
        Assert.IsNull(AppUninstaller.DefaultCleanupSelection([], [owned], true, true));
        Assert.IsNull(AppUninstaller.DefaultCleanupSelection(verified, candidates, false, false));
        Assert.IsNull(AppUninstaller.DefaultCleanupSelection([], [other], true, true));
        Assert.IsEmpty(AppUninstaller.DefaultCleanupSelection([], [], true, true)!);
    }

    [TestMethod]
    public void OpeningReviewRequiresNoExtraStepsAndDefaultsToCancel()
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("zh-Hant");
            using var window = new BeginUninstallTaskWizard();
            var apps = new[] { App("Audio Studio", true), App("Image Editor"), App("Media Player", true) };
            window.Initialize(apps, apps, false);
            window.Show();
            Application.DoEvents();
            var tabs = window.Controls.OfType<TabControl>().Single();
            var start = window.Controls.Find("button2", true).OfType<Button>().Single();
            var cancel = window.Controls.Find("buttonExit", true).OfType<Button>().Single();
            Assert.AreEqual(0, tabs.SelectedIndex);
            Assert.AreEqual("開始卸載", start.Text);
            Assert.IsTrue(start.Enabled);
            Assert.AreSame(cancel, window.CancelButton);
            Assert.AreSame(cancel, window.ActiveControl);
            Assert.IsNull(window.AcceptButton);
            Assert.AreEqual(0, tabs.TabPages[1].Controls.Count);
            Assert.AreEqual(0, tabs.TabPages[2].Controls.Count);
            Assert.IsTrue(start.Height >= window.LogicalToDeviceUnits(40));
            Assert.IsTrue(cancel.Height >= window.LogicalToDeviceUnits(40));
            Assert.IsFalse(start.Bounds.IntersectsWith(cancel.Bounds));
            var profile = window.Controls.Find("checkBoxCleanProfileData", true).OfType<CheckBox>().Single();
            Assert.IsTrue(profile.Visible && profile.Checked && profile.Enabled);
            Assert.Contains("擴充套件", profile.Text);
            Assert.AreEqual("True", BulkCrapUninstaller.Properties.Settings.Default.Properties["CleanProfileData"]!.DefaultValue);
            WindowImage.Capture(window, "Review-zh-Hant.png");
            profile.Checked = false;

            tabs.SelectedIndex = 2;
            var option = window.Controls.Find("checkBoxDeepCleanup", true).OfType<CheckBox>().Single();
            Assert.IsTrue(option.Visible);
            Assert.Contains("登錄機碼", option.Text);
            Assert.AreEqual("True", BulkCrapUninstaller.Properties.Settings.Default.Properties["DeepCleanup"]!.DefaultValue);
            var recycle = window.Controls.Find("checkBoxAutoCleanVerifiedFiles", true).OfType<CheckBox>().Single();
            Assert.IsTrue(recycle.Visible);
            Assert.Contains("資源回收筒", recycle.Text);
            Assert.AreEqual("False", BulkCrapUninstaller.Properties.Settings.Default.Properties["SkipReviewForVerifiedFiles"]!.DefaultValue);
            Assert.AreEqual(option.Checked, recycle.Enabled);
            var registry = window.Controls.Find("checkBoxAutoCleanVerifiedRegistry", true).OfType<CheckBox>().Single();
            var settings = BulkCrapUninstaller.Properties.Settings.Default;
            Assert.IsTrue(registry.Visible);
            Assert.IsFalse(registry.Checked);
            Assert.IsFalse(recycle.Checked);
            Assert.Contains("自動備份", registry.Text);
            Assert.Contains(@"%LOCALAPPDATA%\BCUninstaller\Registry Backups", registry.Text);
            Assert.AreEqual("False", settings.Properties["SkipReviewForVerifiedRegistry"]!.DefaultValue);
            Assert.AreEqual(option.Checked && !settings.AdvancedSimulate, registry.Enabled);
            WindowImage.Capture(window, "Deep-cleanup-option-zh-Hant.png");
            var filesEnabled = recycle.Checked;
            try
            {
                registry.Checked = true;
                Assert.IsTrue(settings.SkipReviewForVerifiedRegistry);
                Assert.AreEqual(filesEnabled, recycle.Checked);
            }
            finally
            {
                registry.Checked = false;
            }
            Assert.IsFalse(settings.SkipReviewForVerifiedRegistry);
            start.PerformClick();
            Assert.AreEqual(0, tabs.SelectedIndex);
            Assert.IsEmpty(window.Results);
            Assert.IsFalse(profile.Checked);
            window.ClientSize = new Size(664, 416);
            window.PerformLayout();
            Assert.IsTrue(start.Visible && cancel.Visible);
            Assert.IsTrue(start.Parent!.ClientRectangle.Contains(start.Bounds));
            Assert.IsTrue(cancel.Parent!.ClientRectangle.Contains(cancel.Bounds));
            var review = tabs.TabPages[0].Controls.OfType<UninstallConfirmation>().Single();
            var list = review.Controls.OfType<ModelListView<UninstallConfirmation.Choice>>().Single();
            foreach (var choice in review.Choices) list.AllColumns[1].Toggle(choice);
            Assert.IsFalse(start.Enabled);
            cancel.PerformClick();
            Assert.IsEmpty(window.Results);
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }
}
