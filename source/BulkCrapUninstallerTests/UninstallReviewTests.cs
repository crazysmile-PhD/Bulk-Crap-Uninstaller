#nullable enable
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using BulkCrapUninstaller.Forms;
using Klocman.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ModelList;
using UninstallTools;
using UninstallTools.Uninstaller;

namespace BulkCrapUninstallerTests;

[STATestClass]
internal sealed class UninstallReviewTests
{
    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PrintWindow(IntPtr window, IntPtr target, uint flags);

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
            RunningApplications.Find(new[] { "Example" }, false, new CancellationToken(true)));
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
            var output = Environment.GetEnvironmentVariable("BCU_TEST_SCREENSHOTS");
            if (!string.IsNullOrEmpty(output))
            {
                Directory.CreateDirectory(output);
                using var image = new Bitmap(window.Width, window.Height);
                // Capture only this synthetic window. The desktop may contain other applications.
                using (var canvas = Graphics.FromImage(image))
                {
                    var dc = canvas.GetHdc();
                    try { Assert.IsTrue(PrintWindow(window.Handle, dc, 2)); }
                    finally { canvas.ReleaseHdc(dc); }
                }
                image.Save(Path.Combine(output, "Review-zh-Hant.png"), ImageFormat.Png);
            }

            tabs.SelectedIndex = 2;
            start.PerformClick();
            Assert.AreEqual(0, tabs.SelectedIndex);
            Assert.IsEmpty(window.Results);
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
