using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using BulkCrapUninstaller.Forms;
using Klocman.Controls;
using Klocman.Tools;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory.InfoAdders;
using UninstallTools.Uninstaller;

namespace BulkCrapUninstallerTests;

[STATestClass]
public sealed class CommonUtilityTests
{
    [TestMethod]
    public void DroppingOneExistingFolderCommitsOnceAndDoesNotMoveTheSource()
    {
        using var selector = new DirectorySelectBox();
        var updates = 0;
        selector.DirectoryPathChanged += (_, _) => updates++;
        static DragEventArgs Drop(DragDropEffects effects, params string[] paths) =>
            new(new DataObject(DataFormats.FileDrop, paths), 0, 0, 0, effects, DragDropEffects.None);

        var folder = Path.GetTempPath();
        var drag = Drop(DragDropEffects.Link | DragDropEffects.Move, folder);
        selector.OnDragEnter(null, drag);
        Assert.AreEqual(DragDropEffects.Link, drag.Effect);
        Assert.AreEqual(string.Empty, selector.DirectoryPath);
        foreach (var invalid in new[]
                 {
                     Drop(DragDropEffects.Copy, folder, folder), Drop(DragDropEffects.Copy, "."),
                     Drop(DragDropEffects.Move, folder), Drop(DragDropEffects.Copy, Path.GetRandomFileName()),
                     Drop(DragDropEffects.Link, Path.Combine(folder, Path.GetRandomFileName()))
                 })
        {
            selector.OnDragDrop(null, invalid);
            Assert.AreEqual(DragDropEffects.None, invalid.Effect);
        }
        Assert.AreEqual(0, updates);
        selector.OnDragDrop(null, drag);
        selector.OnDragDrop(null, Drop(DragDropEffects.Copy, folder));
        Assert.AreEqual(folder, selector.DirectoryPath);
        Assert.AreEqual(1, updates);
    }

    [TestMethod]
    [DataRow("Player 1.21", "Player")]
    [DataRow("Player v2", "Player")]
    [DataRow("Player version 2.1.4", "Player")]
    [DataRow("Player (V2.1)", "Player")]
    [DataRow("Player 2", "Player 2")]
    [DataRow("Player (Beta)", "Player (Beta)")]
    [DataRow("Player 2.3 Helper", "Player 2.3 Helper")]
    [DataRow("Player 1..2", "Player 1..2")]
    [DataRow("3.14", "3.14")]
    public void OnlyDistinctVersionSuffixesAreRemoved(string original, string expected) =>
        Assert.AreEqual(expected, StringTools.StripStringFromVersionNumber(original));

    [TestMethod]
    public void CompanySuffixesRespectWordBoundaries()
    {
        Assert.AreEqual("Zinc", StringTools.PublisherName("Zinc"));
        Assert.AreEqual("Zinc", StringTools.PublisherName("Zinc Corporation, Inc."));
        Assert.AreEqual("Zinc", StringTools.PublisherName("Zinc (R) Limited"));
    }

    [TestMethod]
    public void CheckOnlyTheFinalExtensionAndNeverTreatADirectoryNameAsOne()
    {
        Assert.IsTrue(WindowsTools.HasExecutableExtension(@"C:\Path\File.ExE"));
        Assert.IsTrue(WindowsTools.HasExecutableExtension("File.DLL", true));
        Assert.IsFalse(WindowsTools.HasExecutableExtension("File.DLL"));
        Assert.IsFalse(WindowsTools.HasExecutableExtension("File.exe.txt"));
        Assert.IsFalse(WindowsTools.HasExecutableExtension(@"C:\.exe\README"));
    }

    [TestMethod]
    public void BrowserRegistrationMustPointToAnAbsoluteExecutable()
    {
        Assert.AreEqual(@"C:\Web Browser\web.exe", WebBrowserMarker.TryGetExecutable("\"C:\\Web Browser\\web.exe\" \"%1\""));
        Assert.IsNull(WebBrowserMarker.TryGetExecutable("web.exe /browser"));
        Assert.IsNull(WebBrowserMarker.TryGetExecutable("https://example.com/page"));
        Assert.IsNull(WebBrowserMarker.TryGetExecutable(@"C:\Web\file.bat"));
    }

    [TestMethod]
    [DataRow(UninstallStatus.Completed, false, true)]
    [DataRow(UninstallStatus.Completed, true, false)]
    [DataRow(UninstallStatus.Skipped, false, false)]
    [DataRow(UninstallStatus.Unconfirmed, false, false)]
    [DataRow(UninstallStatus.Failed, false, false)]
    public void PowerRequestsEndWithTheBatchAndOnlyAllowSleepOnRealSuccess(UninstallStatus last, bool simulate, bool canSleep)
    {
        static BulkUninstallEntry Target(UninstallStatus status) => new(new ApplicationUninstallerEntry(), false, status);
        using var task = UninstallManager.CreateBulkUninstallTask([Target(UninstallStatus.Completed), Target(last)],
            new BulkUninstallConfiguration(false, simulate, false));
        Assert.AreEqual(!simulate, UninstallProgressWindow.ShouldDelayShutdown(task, true));
        Assert.IsFalse(UninstallProgressWindow.ShouldDelayShutdown(task, false));
        Assert.IsFalse(UninstallProgressWindow.BatchSucceeded(task));
        task.Start();
        Assert.IsTrue(SpinWait.SpinUntil(() => task.Finished, TimeSpan.FromSeconds(10)));
        Assert.IsFalse(UninstallProgressWindow.ShouldDelayShutdown(task, true));
        Assert.AreEqual(canSleep, UninstallProgressWindow.BatchSucceeded(task));
        task.Aborted = true;
        Assert.IsFalse(UninstallProgressWindow.BatchSucceeded(task));
    }
}
