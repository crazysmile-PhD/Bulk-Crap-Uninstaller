#nullable enable
using System;
using System.IO;
using System.Globalization;
using System.Windows.Forms;
using UniversalUninstaller;
using System.Linq;
using System.Threading;
using Klocman;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Uninstaller;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class FolderRemovalTests
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("bcu-folder-");

    [TestCleanup]
    public void Cleanup()
    {
        if (Directory.Exists(_root.FullName)) Directory.Delete(_root.FullName, true);
    }

    [TestMethod]
    public void InstallerFolderVetoAppliesToTheExactPathAndItsChildrenOnly()
    {
        var folder = Path.Combine(_root.FullName, "App");
        var sibling = Path.Combine(_root.FullName, "AppPlus");
        var child = Path.Combine(folder, "bin");
        bool Contains(string key) => string.Equals(key, folder + '\\', StringComparison.OrdinalIgnoreCase);
        Assert.IsTrue(InstallerFolders.Matches(folder, false, Contains));
        Assert.IsTrue(InstallerFolders.Matches(child, true, Contains));
        Assert.IsFalse(InstallerFolders.Matches(child, false, Contains));
        Assert.IsFalse(InstallerFolders.Matches(sibling, true, Contains));
        Assert.IsFalse(InstallerFolders.Matches(_root.FullName, true, Contains));
    }

    [TestMethod]
    public void AnInstallerRegistrationWithoutATrailingSlashIsAlsoProtected()
    {
        var folder = Path.Combine(_root.FullName, "Example");
        Assert.IsTrue(InstallerFolders.Matches(folder + '\\', false, key => key == folder));
        Assert.IsFalse(InstallerFolders.Matches(folder, true, key =>
            key == Path.TrimEndingDirectorySeparator(Path.GetTempPath())));
    }

    [STATestMethod]
    public void FolderReviewTracksPartialSelectionDefaultsToCancelAndDisablesEmptyDeletion()
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("zh-Hant");
            var app = _root.CreateSubdirectory("Audio Studio");
            var data = app.CreateSubdirectory("Projects");
            var keep = Path.Combine(data.FullName, "Personal recording.wav");
            File.WriteAllBytes(keep, new byte[65536]);
            File.WriteAllBytes(Path.Combine(app.FullName, "Audio Studio.exe"), new byte[2048]);
            File.WriteAllBytes(Path.Combine(data.FullName, "Sample.wav"), new byte[8192]);
            using var window = new UninstallSelection(app);
            window.Show();
            Application.DoEvents();

            var tree = Descendants(window).OfType<TreeView>().Single();
            var remove = Descendants(window).OfType<Button>().Single(b => b.Text == Klocman.Forms.Tools.Buttons.ButtonRemove);
            Assert.AreEqual("刪除", remove.Text);
            Assert.AreSame(window.CancelButton, window.AcceptButton);
            Assert.AreSame<object>(window.CancelButton, window.ActiveControl);
            Assert.IsTrue(remove.Height >= window.LogicalToDeviceUnits(40));
            Assert.IsTrue(tree.ItemHeight >= window.LogicalToDeviceUnits(40));

            var root = tree.Nodes[0];
            var projects = root.Nodes.Cast<TreeNode>().Single(node => node.Text == data.Name);
            projects.Expand();
            projects.Nodes.Cast<TreeNode>().Single(node => node.Text == Path.GetFileName(keep)).Checked = false;
            Assert.IsFalse(root.Checked);
            Assert.IsFalse(projects.Checked);
            Assert.IsTrue(remove.Enabled);
            Assert.IsTrue(Descendants(window).OfType<Label>().Any(label => label.Text.Contains("2 / 5", StringComparison.Ordinal)));
            Application.DoEvents();
            WindowImage.Capture(window, "Folder-review-zh-Hant.png");

            var buttons = Descendants(window).OfType<Button>().ToList();
            buttons.Single(b => b.Text == Klocman.Resources.CommonStrings.ClearSelection).PerformClick();
            Assert.IsFalse(remove.Enabled);
            buttons.Single(b => b.Text == Klocman.Resources.CommonStrings.SelectAll).PerformClick();
            Assert.IsTrue(root.Checked);
            Assert.IsTrue(remove.Enabled);
            window.Size = window.MinimumSize;
            window.PerformLayout();
            Assert.IsTrue(remove.Parent!.ClientRectangle.Contains(remove.Bounds));
            window.CancelButton!.PerformClick();
            Assert.AreNotEqual(0, window.ExitCode);
            Assert.IsTrue(File.Exists(keep));
        }
        finally { CultureInfo.CurrentUICulture = original; }

        static System.Collections.Generic.IEnumerable<Control> Descendants(Control control)
        {
            foreach (Control child in control.Controls)
            {
                yield return child;
                foreach (var nested in Descendants(child)) yield return nested;
            }
        }
    }

    [TestMethod]
    public void AmbiguousPathsSystemAndApplicationRootsAreRejected()
    {
        foreach (var path in new[] { null, "", ".", "..", "relative", @"C:\", @"\\host\share\App",
                     @"\\?\C:\apps\program", @"C:\user\..\other", @"C:\apps\folder.", @"C:\apps\folder:stream",
                     AppContext.BaseDirectory, Path.GetTempPath(), Environment.SystemDirectory,
                     Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                     Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                     Path.Combine(Environment.SystemDirectory, "deeper") })
            Assert.IsFalse(FolderRemoval.IsCandidate(path), path);
    }

    [TestMethod]
    public void AChangedFileStopsTheWholePlanBeforeAnySiblingIsRemoved()
    {
        var file = Path.Combine(_root.FullName, "first.txt");
        File.WriteAllText(file, "first");
        var sibling = Path.Combine(_root.FullName, "second.txt");
        File.WriteAllText(sibling, "second");
        var plan = FolderRemoval.Review(_root.FullName);
        File.AppendAllText(file, " modified");
        Assert.Throws<IOException>(() => plan.DeleteSelected());
        Assert.IsTrue(File.Exists(sibling));
        Assert.AreEqual("first modified", File.ReadAllText(file));
    }

    [TestMethod]
    public void AReplacementDirectoryIsNeverDeleted()
    {
        var old = _root.CreateSubdirectory("target");
        File.WriteAllText(Path.Combine(old.FullName, "data.txt"), "data");
        var plan = FolderRemoval.Review(old.FullName);
        Directory.Move(old.FullName, Path.Combine(_root.FullName, "before"));
        var replacement = _root.CreateSubdirectory("target");
        Assert.Throws<IOException>(() => plan.DeleteSelected());
        Assert.IsTrue(Directory.Exists(replacement.FullName));
    }

    [TestMethod]
    public void SelectingNothingOrCancellingNeverRemovesFiles()
    {
        var folder = _root.CreateSubdirectory("keep");
        var plan = FolderRemoval.Review(_root.FullName);
        plan.Root.Select(false);
        Assert.AreEqual(1, plan.DeleteSelected());
        Assert.IsTrue(Directory.Exists(folder.FullName));
        Assert.Throws<OperationCanceledException>(() => FolderRemoval.Review(_root.FullName, new CancellationToken(true)));
    }

    [TestMethod, TestCategory("RefactorRegression")]
    public void RecheckingTheLeafCannotImplicitlySelectItsAncestorsAtTheDepthLimit()
    {
        var folder = _root;
        for (var i = 0; i < ScanBudget.MaxDepth; i++) folder = folder.CreateSubdirectory("a");
        File.WriteAllText(Path.Combine(folder.FullName, "keep"), "a");
        var plan = FolderRemoval.Review(_root.FullName);
        var leaf = plan.Entries[^1];
        leaf.Select(false);
        Assert.IsFalse(plan.HasSelection);
        leaf.Select(true);
        Assert.AreSame(leaf, plan.Entries.Single(item => item.Selected));
        Assert.AreEqual(1, plan.Root.SelectedCount);
        plan.Root.Select(true);
        Assert.IsTrue(plan.Entries.All(item => item.Selected));
        Assert.AreEqual(plan.Entries.Count, plan.Root.SelectedCount);
        plan.Root.Select(false);
        Assert.IsFalse(plan.Entries.Any(item => item.Selected));
    }

    [TestMethod]
    public void ReviewTotalsMatchThePlanAfterPartialSelectionWithoutDoubleCountingFolders()
    {
        var folder = _root.CreateSubdirectory("Data");
        File.WriteAllText(Path.Combine(folder.FullName, "keep"), "12345");
        File.WriteAllText(Path.Combine(folder.FullName, "other"), "123");
        File.WriteAllText(Path.Combine(_root.FullName, "app"), "12");
        var plan = FolderRemoval.Review(_root.FullName);
        var root = plan.Root;
        var data = root.Children.Single(item => item.Info.Name == "Data");
        var keep = data.Children.Single(item => item.Info.Name == "keep");
        Assert.AreEqual((5, 10L), (root.Count, root.Bytes));
        Assert.AreEqual((5, 10L), (root.SelectedCount, root.SelectedBytes));

        keep.Select(false);
        keep.Select(false);
        Assert.AreEqual((1, 3L), (data.SelectedCount, data.SelectedBytes));
        Assert.AreEqual((2, 5L), (root.SelectedCount, root.SelectedBytes));
        keep.Select(true);
        Assert.IsFalse(data.Selected);
        Assert.AreEqual((3, 10L), (root.SelectedCount, root.SelectedBytes));
        data.Select(true);
        Assert.AreEqual((4, 10L), (root.SelectedCount, root.SelectedBytes));
        data.Select(false);
        Assert.AreEqual((1, 2L), (root.SelectedCount, root.SelectedBytes));
        root.Select(false);
        Assert.IsFalse(plan.HasSelection);
        Assert.AreEqual((0, 0L), (root.SelectedCount, root.SelectedBytes));
        root.Select(true);
        Assert.AreEqual((5, 10L), (root.SelectedCount, root.SelectedBytes));
        Assert.AreEqual((3, 8L), (data.SelectedCount, data.SelectedBytes));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ExcludedFilesArePreservedAndPartialRemovalIsNotSuccess(bool sharedReader)
    {
        var folder = _root.CreateSubdirectory("data");
        var keep = Path.Combine(folder.FullName, "personal.txt");
        var remove = Path.Combine(folder.FullName, "remove.txt");
        File.WriteAllText(keep, "keep");
        File.WriteAllText(remove, "delete");
        var plan = FolderRemoval.Review(_root.FullName);
        Assert.AreEqual(10L, plan.Root.Bytes);
        plan.Root.Children.Single().Children.Single(x => x.Info.FullName == keep).Select(false);
        Assert.IsFalse(plan.Root.Selected);
        using var held = sharedReader
            ? new StreamReader(File.Open(remove, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            : null;
        Assert.AreEqual(FolderRemoval.PartialExitCode, plan.DeleteSelected());
        Assert.AreEqual(1, plan.RemovedCount);
        Assert.AreEqual("keep", File.ReadAllText(keep));
        if (held != null) Assert.AreEqual("delete", held.ReadToEnd());

        // A shared reader can keep the name visible while deletion is pending.
        // Neither a deleted nor a pending file should admit a new reader.
        try
        {
            using var reopened = File.OpenRead(remove);
            Assert.Fail("The selected file can still be opened.");
        }
        catch (FileNotFoundException) { }
        catch (UnauthorizedAccessException) { }
    }

    [TestMethod]
    public void AReviewedNestedFixtureIsRemovedWithoutPolling()
    {
        var child = _root.CreateSubdirectory("資料");
        File.WriteAllText(Path.Combine(child.FullName, "file.txt"), "abc");
        var plan = FolderRemoval.Review(_root.FullName);
        Assert.AreEqual(0, plan.DeleteSelected());
        Assert.IsFalse(Directory.Exists(_root.FullName));
    }

    [TestMethod]
    public void FolderRemovalRequiresExclusiveOwnershipInACompleteSnapshot()
    {
        var app = new ApplicationUninstallerEntry
        {
            InstallLocation = _root.FullName, UninstallerKind = UninstallerType.SimpleDelete
        };
        var other = new ApplicationUninstallerEntry { InstallLocation = _root.FullName };
        Assert.IsTrue(new InventorySnapshot([app], true).CanRemoveFolders([app]));
        Assert.IsFalse(new InventorySnapshot([app], false).CanRemoveFolders([app]));
        Assert.IsFalse(new InventorySnapshot([app, other], true).CanRemoveFolders([app]));
        other.InstallLocation = Path.Combine(_root.FullName, "nested");
        Assert.IsFalse(new InventorySnapshot([other, app], true).CanRemoveFolders([app]));
        Assert.IsFalse(new InventorySnapshot([other], true).CanRemoveFolders([app]));
    }

    [TestMethod]
    public void StaleShellCommandsNeverReplaceAMissingFolderHelper()
    {
        var entry = new ApplicationUninstallerEntry
        {
            InstallLocation = _root.CreateSubdirectory("Product & Tools").FullName,
            UninstallerKind = UninstallerType.SimpleDelete,
            QuietUninstallString = "cmd.exe /c stale"
        };
        Assert.IsNull(FolderRemoval.FindHelper(_root.FullName));
        Assert.Throws<IOException>(() => UninstallManager.CreateFolderStartInfo(entry, _root.FullName, true));
        var helper = Path.Combine(_root.FullName, FolderRemoval.Executable);
        File.WriteAllText(helper, "placeholder");
        Assert.AreEqual(helper, FolderRemoval.FindHelper(_root.FullName));
        var start = UninstallManager.CreateFolderStartInfo(entry, _root.FullName, true);
        Assert.AreEqual(helper, start.FileName);
        CollectionAssert.AreEqual(new[] { "/Q", entry.InstallLocation }, start.ArgumentList);
        Assert.AreEqual(string.Empty, start.Arguments);
        entry.IsProtected = true;
        Assert.Throws<IOException>(() => UninstallManager.CreateFolderStartInfo(entry, _root.FullName, true));
    }

    [TestMethod]
    [TestCategory("P1Regression")]
    public void CancellingBeforeTheFirstDeletionIsStillSkipped()
    {
        File.WriteAllText(Path.Combine(_root.FullName, "keep.txt"), "keep");
        var plan = FolderRemoval.Review(_root.FullName);
        using var stop = new CancellationTokenSource();
        var error = Assert.Throws<OperationCanceledException>(() =>
            plan.DeleteSelected((_, _) => stop.Cancel(), stop.Token));
        Assert.AreEqual(0, plan.RemovedCount);
        Assert.AreEqual(1, UninstallSelection.RemovalExitCode(1, error));
        Assert.AreEqual("keep", File.ReadAllText(Path.Combine(_root.FullName, "keep.txt")));
    }

    [TestMethod]
    [TestCategory("P1Regression")]
    [DataRow(true)]
    [DataRow(false)]
    public void CancellationAfterOneDeletionReportsPartialRemoval(bool selectRoot)
    {
        File.WriteAllText(Path.Combine(_root.FullName, "one.txt"), "one");
        File.WriteAllText(Path.Combine(_root.FullName, "two.txt"), "two");
        var plan = FolderRemoval.Review(_root.FullName);
        if (!selectRoot)
        {
            plan.Root.Select(false);
            foreach (var child in plan.Root.Children) child.Select(true);
        }
        using var stop = new CancellationTokenSource();
        var result = plan.DeleteSelected((done, total) =>
        {
            Assert.AreEqual(selectRoot ? 3 : 2, total);
            if (done == 1) stop.Cancel();
        }, stop.Token);
        Assert.AreEqual(1, plan.RemovedCount);
        Assert.HasCount(1, Directory.GetFiles(_root.FullName));
        Assert.AreEqual(FolderRemoval.PartialExitCode, result);
        Assert.AreEqual(result, UninstallSelection.RemovalExitCode(result, new OperationCanceledException(stop.Token)));
    }

    [TestMethod]
    [TestCategory("P1Regression")]
    public void CancellationAfterTheLastDeletionPreservesSuccessAndIoErrorsStillFail()
    {
        File.WriteAllText(Path.Combine(_root.FullName, "one.txt"), "one");
        var plan = FolderRemoval.Review(_root.FullName);
        var result = plan.DeleteSelected();
        Assert.IsFalse(Directory.Exists(_root.FullName));
        Assert.AreEqual(plan.Root.SelectedCount, plan.RemovedCount);
        Assert.AreEqual(0, UninstallSelection.RemovalExitCode(result, new OperationCanceledException()));
        Assert.AreEqual(161, UninstallSelection.RemovalExitCode(result, new IOException()));
    }
}
