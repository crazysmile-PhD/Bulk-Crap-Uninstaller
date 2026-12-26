#nullable enable
using System;
using System.Diagnostics;
using System.IO;
using System.Globalization;
using UninstallTools;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using BulkCrapUninstaller.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BulkCrapUninstallerTests;

[STATestClass]
public sealed class ForceCloseTests
{
    [TestMethod]
    public void TheUninstallerAndSystemAreExcludedFromForceClose()
    {
        using var current = Process.GetCurrentProcess();
        var self = RunningApplications.Instance.Capture(current);
        Assert.IsFalse(self.CanForceClose());
        Assert.IsFalse((self with { Id = 4 }).CanForceClose());
        using var review = new RunningApplications.ForceCloseDialog([self]);
        Assert.IsFalse(review.HasChoices);
        Assert.IsEmpty(review.Selection);
    }

    [TestMethod]
    public void OnlyExplicitlyCheckedCurrentInstancesCanBeEnded()
    {
        var original = CultureInfo.CurrentUICulture;
        var root = Directory.CreateTempSubdirectory("bcu-close-");
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("zh-Hant");
            var marker = Path.Combine(root.FullName, "started");
            var command = DiscoveryQueryProbe.Start("quiet");
            command.Environment["BCU_QUERY_MARKER"] = marker;
            command.CreateNoWindow = true;
            using var child = Process.Start(command) ?? throw new IOException("Cannot start the disposable process.");
            try
            {
                Assert.IsTrue(SpinWait.SpinUntil(() => File.Exists(marker), TimeSpan.FromSeconds(10)));
                var expected = RunningApplications.Instance.Capture(child);
                var stale = expected with { Started = expected.Started.AddTicks(-1) };
                var renamed = expected with { Name = expected.Name + "-other" };
                var guessed = expected with { WarningOnly = true };
                Assert.IsFalse(stale.TryForceClose());
                Assert.IsFalse(renamed.TryForceClose());
                Assert.IsFalse(guessed.TryForceClose());
                Assert.IsFalse(child.HasExited);
                if (child.SessionId == 0)
                {
                    Assert.IsFalse(expected.CanForceClose());
                    return;
                }

                var app = new ApplicationUninstallerEntry { SortedExecutables = [child.MainModule!.FileName] };
                var matches = RunningApplications.Find([app], [app], false, CancellationToken.None);
                Assert.Contains(expected, matches);
                var page = RunningApplications.CreatePage([expected]);
                Assert.HasCount(3, page.Buttons);
                Assert.AreSame(page.Buttons[2], page.DefaultButton);
                using var review = new RunningApplications.ForceCloseDialog([expected, stale, renamed, guessed]);
                Assert.AreSame((Button?)review.CancelButton, review.ActiveControl);
                var list = review.Controls.OfType<CheckedListBox>().Single();
                Assert.AreEqual(expected.Label, list.Items.Cast<string>().Single());
                var force = review.Controls.OfType<FlowLayoutPanel>().Single().Controls
                    .OfType<Button>().Single(b => b.DialogResult == DialogResult.OK);
                Assert.IsFalse(force.Enabled);
                Assert.IsEmpty(review.Selection);
                list.SetItemChecked(0, true);
                Assert.IsTrue(force.Enabled);
                Assert.AreEqual(expected, review.Selection.Single());
                review.Show();
                WindowImage.Capture(review, "Force-close-zh-Hant.png");
                var warning = review.Controls.OfType<Label>().Single();
                Assert.IsTrue(warning.Right <= review.ClientSize.Width);
                Assert.IsTrue(warning.Height > warning.Font.Height + warning.Padding.Vertical);
                list.SetItemChecked(0, false);
                Assert.IsFalse(force.Enabled);
                Assert.IsEmpty(review.Selection);
                Assert.IsFalse(child.HasExited);
                Assert.IsTrue(expected.TryForceClose());
                Assert.IsTrue(child.WaitForExit(5000));
            }
            finally
            {
                if (!child.HasExited) child.Kill();
                child.WaitForExit(5000);
            }
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
            root.Delete(true);
        }
    }
}
