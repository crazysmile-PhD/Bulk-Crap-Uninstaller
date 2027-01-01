#nullable enable
using System;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using BulkCrapUninstaller.Forms;
using BulkCrapUninstaller.Functions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ModelList;
using UninstallTools;
using UninstallTools.Uninstaller;

namespace BulkCrapUninstallerTests;

[STATestClass]
[TestCategory("P3Regression")]
[TestCategory("BCU-57")]
public sealed class ProgressHelpTests
{
    [TestMethod]
    public void EveryTranslationIncludesTheLimitAndTheSkippableCount()
    {
        var type = typeof(UninstallProgressWindow);
        foreach (var (culture, template) in CompiledFormats.Read(type.Assembly, new ComponentResourceManager(type),
                     "label3.Text", "zh-Hant", 2))
        {
            var result = string.Format(culture, template, 87, 42);
            StringAssert.Contains(result, "87", StringComparison.Ordinal);
            StringAssert.Contains(result, "42", StringComparison.Ordinal);
            StringAssert.Contains(result, "MSI", StringComparison.Ordinal);
        }
    }

    [TestMethod]
    [DataRow(UninstallerType.Msiexec, UninstallStatus.Uninstalling, false)]
    [DataRow(UninstallerType.Msiexec, UninstallStatus.Waiting, true)]
    [DataRow(UninstallerType.InnoSetup, UninstallStatus.Uninstalling, true)]
    [DataRow(UninstallerType.InnoSetup, UninstallStatus.Completed, false)]
    public void InstructionsFollowTheLiveLimitAndSkipAction(UninstallerType kind, UninstallStatus status, bool canSkip)
    {
        var entry = new BulkUninstallEntry(new ApplicationUninstallerEntry
        {
            DisplayName = "Example", UninstallerKind = kind
        }, false, status);
        using var task = UninstallManager.CreateBulkUninstallTask([entry], new(false, true, false));
        using var window = new UninstallProgressWindow(task, _ => Assert.Fail(), _ => false,
            new ExitGuard(() => false, () => Assert.Fail()), new ProgressActions { Completed = _ => Assert.Fail() });
        var list = (ModelListView<BulkUninstallEntry>)window.Controls.Find("objectListView1", true).Single();
        var toolbar = (ToolStrip)window.Controls.Find("toolStrip1", true).Single();
        var label = (Label)window.Controls.Find("label3", true).Single();
        _ = list.Handle;
        window.RefreshProgress();
        var template = new ComponentResourceManager(typeof(UninstallProgressWindow)).GetString("label3.Text", CultureInfo.CurrentUICulture)!;
        void Check(int limit, int skippable)
        {
            Assert.AreEqual(skippable > 0, toolbar.Items["toolStripButtonSkip"]!.Enabled);
            Assert.AreEqual(skippable > 0, list.ContextMenuStrip!.Items["skipToolStripMenuItem"]!.Enabled);
            Assert.AreEqual(string.Format(CultureInfo.CurrentCulture, template, limit, skippable), label.Text);
            StringAssert.Contains(label.Text, limit.ToString(CultureInfo.CurrentCulture), StringComparison.Ordinal);
        }
        Check(1, 0);
        list.SelectObjects([entry]);
        Check(1, canSkip ? 1 : 0);
        task.ConcurrentUninstallerCount = 9;
        window.RefreshProgress();
        Check(9, canSkip ? 1 : 0);
        if (status != UninstallStatus.Uninstalling || kind != UninstallerType.Msiexec) return;

        var options = new BulkUninstallEntry.RunUninstallerOptions(false, false, true, task);
        var polls = 0;
        entry.WaitForProcesses(options, () => ++polls == 1 ? ProcessWait.SameDirectory : ProcessWait.Exited, _ =>
        {
            window.RefreshProgress();
            Check(9, 1);
            return true;
        }, TimeProvider.System);
        Assert.AreEqual(2, polls);
        window.RefreshProgress();
        Check(9, 0);
    }
}
