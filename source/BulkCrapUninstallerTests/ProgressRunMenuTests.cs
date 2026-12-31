#nullable enable
using System;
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
[TestCategory("BCU-56")]
public sealed class ProgressRunMenuTests
{
    [TestMethod]
    [DataRow(UninstallStatus.Waiting, true, false, true)]
    [DataRow(UninstallStatus.Failed, true, false, true)]
    [DataRow(UninstallStatus.Skipped, true, false, true)]
    [DataRow(UninstallStatus.Uninstalling, true, false, false)]
    [DataRow(UninstallStatus.Completed, true, false, false)]
    [DataRow(UninstallStatus.Failed, false, false, false)]
    [DataRow(UninstallStatus.Waiting, true, true, false)]
    [DataRow(UninstallStatus.Unconfirmed, true, false, false)]
    public void ContextMenuAndToolbarUseTheSameEligibility(UninstallStatus status, bool command, bool aborted, bool expected)
    {
        var entry = new BulkUninstallEntry(new ApplicationUninstallerEntry
        {
            DisplayName = "Example", UninstallString = command ? "sample.exe" : string.Empty
        }, false, status);
        var done = new BulkUninstallEntry(new ApplicationUninstallerEntry { DisplayName = "Done" }, false, UninstallStatus.Completed);
        using var task = UninstallManager.CreateBulkUninstallTask([entry, done], new(false, true, false));
        task.Aborted = aborted;
        using var window = new UninstallProgressWindow(task, _ => Assert.Fail(), _ => false,
            new ExitGuard(() => false, () => Assert.Fail()), new ProgressActions { Completed = _ => Assert.Fail() });
        var list = (ModelListView<BulkUninstallEntry>)window.Controls.Find("objectListView1", true).Single();
        var toolbar = (ToolStrip)window.Controls.Find("toolStrip1", true).Single();
        var run = toolbar.Items["toolStripButtonRun"]!;
        var menu = list.ContextMenuStrip!.Items["runNowToolStripMenuItem"]!;
        _ = list.Handle;
        window.RefreshProgress();
        list.SelectObjects([entry]);
        Assert.AreEqual(expected, run.Enabled);
        Assert.AreEqual(expected, menu.Enabled);
        list.MultiSelect = true;
        list.SelectObjects([entry, done]);
        Assert.HasCount(2, list.SelectedObjects);
        Assert.AreEqual(expected, run.Enabled);
        Assert.AreEqual(expected, menu.Enabled);
        task.Aborted = true;
        window.RefreshProgress();
        Assert.IsFalse(run.Enabled);
        Assert.IsFalse(menu.Enabled);
    }
}
