#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Klocman;
using Klocman.Tools;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Win32;
using UninstallTools.Startup.Normal;
using UninstallTools.Startup.Task;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class StartupSafetyTests
{
    private readonly string _root = @"Software\BCUStartupTests." + Guid.NewGuid().ToString("N");
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("bcu-shortcut-");
    private const string Name = "Fixture";
    private const string Command = @"C:\Fixture\test.exe --test";

    [TestCleanup]
    public void Cleanup()
    {
        Registry.CurrentUser.DeleteSubKeyTree(_root, false);
        _folder.Delete(true);
    }

    private StartupPointData Point(string label) => new(false, true, false, false, label,
        @"HKEY_CURRENT_USER\" + _root + "\\" + label, @"HKEY_CURRENT_USER\" + _root + "\\" + label + "State");

    private static StartupEntry Read(StartupPointData point) =>
        StartupEntryFactory.Read([point], ex => Assert.Fail(ex.Message)).Single();

    [TestMethod]
    [TestCategory("RefactorRegression")]
    [TestCategory("BCU-89")]
    [DataRow("appeared", false)]
    [DataRow("removed", true)]
    [DataRow("type", false)]
    [DataRow("content", false)]
    [DataRow("content", true)]
    [DataRow("unchanged", false)]
    [DataRow("absent", false)]
    public void TogglingAnItemMustPreserveAChangedApproval(string change, bool disabled)
    {
        var point = Point("Fixture");
        using var run = RegistryTools.CreateSubKeyRecursively(point.Path);
        using var flags = RegistryTools.CreateSubKeyRecursively(point.ApprovalPath);
        run.SetValue(Name, Command);
        var bytes = new byte[12];
        bytes[0] = disabled ? (byte)3 : (byte)2;
        if (change is not ("appeared" or "absent")) flags.SetValue(Name, bytes);
        var entry = Read(point);
        Assert.AreEqual(disabled, entry.Disabled);
        switch (change)
        {
            case "appeared": flags.SetValue(Name, bytes); break;
            case "removed": flags.DeleteValue(Name); break;
            case "type": flags.SetValue(Name, "external"); break;
            case "content": bytes[^1] = 7; flags.SetValue(Name, bytes); break;
            default:
                entry.Disabled = !disabled;
                Assert.AreEqual(!disabled, Read(point).Disabled);
                entry.Disabled = disabled;
                Assert.AreEqual(disabled, Read(point).Disabled);
                return;
        }
        Assert.Throws<IOException>(() => entry.Disabled = !disabled);
        Assert.AreEqual(disabled, entry.Disabled);
        if (change == "removed") Assert.IsNull(flags.GetValue(Name));
        else if (change == "type") Assert.AreEqual("external", flags.GetValue(Name));
        else CollectionAssert.AreEqual(bytes, (byte[])flags.GetValue(Name)!);
        Assert.AreEqual(Command, run.GetValue(Name));
    }

    [TestMethod]
    public void DiscoveryDoesNotCreateMissingRunOrApprovalKeys()
    {
        var point = Point("Source");
        Assert.IsEmpty(StartupEntryFactory.Read([point], _ => Assert.Fail()));
        using var missing = Registry.CurrentUser.OpenSubKey(_root);
        Assert.IsNull(missing);
        using var source = RegistryTools.CreateSubKeyRecursively(point.Path);
        source.SetValue(Name, Command);
        Assert.IsFalse(Read(point).Disabled);
        using var approval = RegistryTools.OpenRegistryKey(point.ApprovalPath);
        Assert.IsNull(approval);
    }

    [TestMethod]
    public void ReusingTheSameNameCannotDeleteOrDisableANewCommand()
    {
        var point = Point("Source");
        using var source = RegistryTools.CreateSubKeyRecursively(point.Path);
        source.SetValue(Name, Command);
        var entry = Read(point);
        source.SetValue(Name, "other");
        Assert.Throws<IOException>(entry.Delete);
        Assert.Throws<IOException>(() => entry.Disabled = true);
        Assert.AreEqual("other", source.GetValue(Name));
        using var approval = RegistryTools.OpenRegistryKey(point.ApprovalPath);
        Assert.IsNull(approval);
    }

    [TestMethod]
    public void MovingAValueCannotClobberAnotherStartupItem()
    {
        var point = Point("Source");
        var target = Point("Destination");
        using var source = RegistryTools.CreateSubKeyRecursively(point.Path);
        using var destination = RegistryTools.CreateSubKeyRecursively(target.Path);
        source.SetValue(Name, Command);
        destination.SetValue("FIXTURE", "keep");
        var entry = Read(point);
        Assert.Throws<IOException>(() => StartupEntryManager.Move(entry, target));
        Assert.AreEqual("keep", destination.GetValue(Name));
        Assert.AreEqual(Command, source.GetValue(Name));
        Assert.AreSame(point, entry.Point);
    }

    [TestMethod]
    public void MovingKeepsTheOriginalValueTypeAndDisabledState()
    {
        const string raw = @"C:\Fixture\app.exe %TEMP%";
        var point = Point("Source");
        var target = Point("Destination");
        using var source = RegistryTools.CreateSubKeyRecursively(point.Path);
        source.SetValue(Name, raw, RegistryValueKind.ExpandString);
        var entry = Read(point);
        entry.Disabled = true;
        Assert.IsTrue(Read(point).Disabled);
        StartupEntryManager.Move(entry, target);
        Assert.IsNull(source.GetValue(Name));
        using var destination = RegistryTools.OpenRegistryKey(target.Path)!;
        Assert.AreEqual(RegistryValueKind.ExpandString, destination.GetValueKind(Name));
        Assert.AreEqual(raw, destination.GetValue(Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames));
        Assert.IsTrue(Read(target).Disabled);
        Assert.AreSame(target, entry.Point);
        entry.Delete();
        Assert.IsNull(destination.GetValue(Name));
    }

    [TestMethod]
    public void ShortcutCollisionPreservesBothFilesAndAReplacedShortcutIsNeverRemoved()
    {
        var a = _folder.CreateSubdirectory("a");
        var b = _folder.CreateSubdirectory("b");
        const string name = "same.lnk";
        var source = Path.Combine(a.FullName, name);
        var destination = Path.Combine(b.FullName, name);
        File.WriteAllText(source, "first");
        File.WriteAllText(destination, "second");
        var point = Point("a") with { Path = a.FullName, IsRegKey = false };
        var target = Point("b") with { Path = b.FullName, IsRegKey = false };
        var entry = new StartupEntry(point, name, Command, RegistryValueKind.String, false, FileSystemGuard.ReadIdentity(source, false));
        Assert.Throws<IOException>(() => StartupEntryManager.Move(entry, target));
        Assert.AreEqual("first", File.ReadAllText(source));
        Assert.AreEqual("second", File.ReadAllText(destination));
        File.Move(source, Path.Combine(a.FullName, "original.lnk"));
        File.WriteAllText(source, "replacement");
        Assert.Throws<IOException>(entry.Delete);
        Assert.AreEqual("replacement", File.ReadAllText(source));
    }

    [TestMethod]
    public void NestedReplacedOrSharedTasksCannotPassAReview()
    {
        Assert.IsTrue(TaskRegistration.IsRootTask("App", @"\App"));
        Assert.IsFalse(TaskRegistration.IsRootTask("App", @"\Folder\App"));
        Assert.IsFalse(TaskRegistration.IsRootTask(@"Folder\App", @"\Folder\App"));
        Assert.IsFalse(TaskRegistration.IsRootTask("..", @"\.."));
        var expected = new TaskRegistration("App", "one action", true);
        expected.Verify(expected with { });
        Assert.ThrowsExactly<IOException>(() => expected.Verify(expected with { Name = "Other" }));
        Assert.ThrowsExactly<IOException>(() => expected.Verify(expected with { Xml = "a different action" }));
        Assert.ThrowsExactly<IOException>(() => expected.Verify(expected with { Enabled = false }));
    }

    [TestMethod]
    public void TaskBackupPreservesTheDeclaredEncodingAndOnlyContainsTheReviewedDefinition()
    {
        const string xml = """
            <?xml version="1.0" encoding="UTF-16"?>
            <Task xmlns="urn:test"><Actions><Exec><Command>C:\測試\程式.exe</Command></Exec></Actions></Task>
            """;
        var command = TaskEntryFactory.SingleAction(xml);
        Assert.IsNotNull(command);
        var entry = new TaskEntry(new TaskRegistration("程式", xml, true), command);
        entry.CreateBackup(_folder.FullName);
        var file = _folder.GetFiles("*.xml").Single();
        Assert.AreEqual(xml, File.ReadAllText(file.FullName));
        Assert.AreEqual("Task", System.Xml.Linq.XDocument.Load(file.FullName).Root?.Name.LocalName);
    }

    [TestMethod]
    public void ATaskWithOtherActionsCannotBelongToOneExecutable()
    {
        static string Task(string actions) => $"<Task xmlns='urn:test'><Actions>{actions}</Actions></Task>";
        const string run = @"<Exec><Command>C:\Fixture\app.exe</Command><Arguments>--test</Arguments></Exec>";
        Assert.IsNull(TaskEntryFactory.SingleAction(Task(run + run)));
        Assert.IsNull(TaskEntryFactory.SingleAction(Task("<ComHandler/>" + run)));
        Assert.IsNull(TaskEntryFactory.SingleAction(Task("<Exec/>")));
        Assert.IsNull(TaskEntryFactory.SingleAction(Task("<Exec><Command>one</Command><Command>two</Command></Exec>")));
        Assert.ThrowsExactly<System.Xml.XmlException>(() => TaskEntryFactory.SingleAction("<!DOCTYPE Task>" + Task(run)));
        var command = TaskEntryFactory.SingleAction(Task(run));
        Assert.IsNotNull(command);
        Assert.AreEqual(@"C:\Fixture\app.exe", command.FileName);
        Assert.AreEqual("--test", command.Arguments);
    }

    [TestMethod]
    [TestCategory("P1Regression")]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void AFailedSourceRemovalRevertsOnlyNewRegistryValues(bool disabled, bool existingApproval)
    {
        var source = Point("Source");
        var target = Point("Target");
        using var from = RegistryTools.CreateSubKeyRecursively(source.Path);
        from.SetValue(Name, Command, RegistryValueKind.ExpandString);
        using var state = RegistryTools.CreateSubKeyRecursively(target.ApprovalPath);
        byte[] prior = [3, 7, 5, 3];
        if (existingApproval) state.SetValue(Name, prior);
        var item = Read(source);
        item.Disabled = disabled;
        var failure = new IOException("source removal failed");
        var error = Assert.Throws<IOException>(() => StartupEntryManager.Move(item, target, _ =>
        {
            Assert.AreEqual(disabled, Read(target).Disabled);
            throw failure;
        }));
        Assert.AreSame(failure, error);
        Assert.AreSame(source, item.Point);
        Assert.AreEqual(Command, Read(source).RawValue);
        using var dest = RegistryTools.OpenRegistryKey(target.Path);
        Assert.IsNull(dest?.GetValue(Name));
        if (existingApproval) CollectionAssert.AreEqual(prior, (byte[])state.GetValue(Name)!);
        else Assert.IsNull(state.GetValue(Name));
    }

    [TestMethod]
    [TestCategory("P1Regression")]
    [DataRow(false)]
    [DataRow(true)]
    public void FailedMoveNeverDeletesReplacedRegistryData(bool approvalChanged)
    {
        var source = Point("Source");
        var target = Point("Target");
        using var from = RegistryTools.CreateSubKeyRecursively(source.Path);
        from.SetValue(Name, Command);
        var item = Read(source);
        item.Disabled = true;
        using var dest = RegistryTools.CreateSubKeyRecursively(target.Path);
        using var state = RegistryTools.CreateSubKeyRecursively(target.ApprovalPath);
        byte[] newer = [3, 4, 5, 6];
        var error = Assert.Throws<IOException>(() => StartupEntryManager.Move(item, target, _ =>
        {
            if (approvalChanged) state.SetValue(Name, newer);
            else dest.SetValue(Name, "replacement");
            throw new IOException("source removal failed");
        }));
        Assert.AreSame(source, item.Point);
        Assert.AreEqual(Command, from.GetValue(Name));
        if (approvalChanged)
        {
            CollectionAssert.AreEqual(newer, (byte[])state.GetValue(Name)!);
            Assert.IsNull(dest.GetValue(Name));
        }
        else Assert.AreEqual("replacement", dest.GetValue(Name));
        Assert.Contains(source.Path, error.Message);
        Assert.Contains(target.Path, error.Message);
    }

    [TestMethod]
    [TestCategory("P1Regression")]
    public void InvalidExistingApprovalIsNeverOverwritten()
    {
        var source = Point("Source");
        var target = Point("Target");
        using var from = RegistryTools.CreateSubKeyRecursively(source.Path);
        from.SetValue(Name, Command);
        using var state = RegistryTools.CreateSubKeyRecursively(target.ApprovalPath);
        state.SetValue(Name, "unknown state");
        var item = Read(source);
        item.Disabled = true;
        Assert.Throws<IOException>(() => StartupEntryManager.Move(item, target));
        Assert.AreEqual("unknown state", state.GetValue(Name));
        Assert.AreEqual(Command, from.GetValue(Name));
    }

    private (StartupEntry Item, StartupPointData Target, string From, string To) Shortcut(string? workingDirectory = null)
    {
        var folder = _folder.CreateSubdirectory("left").FullName;
        var destination = _folder.CreateSubdirectory("right").FullName;
        var marker = Path.Combine(_folder.FullName, "empty.txt");
        File.WriteAllText(marker, "");
        const string name = "example.lnk";
        var path = Path.Combine(folder, name);
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true)!)!;
        try
        {
            dynamic link = shell.CreateShortcut(path);
            try
            {
                link.TargetPath = marker;
                if (workingDirectory != null) link.WorkingDirectory = workingDirectory;
                link.Save();
            }
            finally { Marshal.ReleaseComObject(link); }
        }
        finally { Marshal.ReleaseComObject(shell); }
        var source = Point("Source") with { IsRegKey = false, Path = folder };
        var target = Point("Target") with { IsRegKey = false, Path = destination };
        return (Read(source), target, path, Path.Combine(destination, name));
    }

    [STATestMethod]
    [TestCategory("P1Regression")]
    public void AReadLockOnTheSourceCannotLeaveADuplicateShortcut()
    {
        var (item, target, from, to) = Shortcut();
        var original = item.Point;
        using (File.Open(from, FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.Throws<IOException>(() => StartupEntryManager.Move(item, target));
        Assert.AreSame(original, item.Point);
        Assert.IsTrue(item.StillExists());
        Assert.IsFalse(File.Exists(to));
        Assert.IsEmpty(Directory.GetFileSystemEntries(target.Path));

        StartupEntryManager.Move(item, target);
        Assert.AreSame(target, item.Point);
        Assert.IsTrue(item.StillExists());
        Assert.IsFalse(File.Exists(from));
        Assert.AreEqual(item.RawValue, Read(target).RawValue);
    }

    [STATestMethod]
    [TestCategory("P1Regression")]
    public void VerificationFailureUndoesTheCopiedShortcutAndNewDisabledState()
    {
        var (item, target, from, to) = Shortcut();
        var stale = new StartupEntry(item.Point, item.EntryLongName, "different command",
            item.ValueKind, true, item.Shortcut);
        Assert.Throws<IOException>(() => StartupEntryManager.Move(stale, target));
        Assert.IsTrue(File.Exists(from));
        Assert.IsFalse(File.Exists(to));
        using var state = RegistryTools.OpenRegistryKey(target.ApprovalPath);
        Assert.IsNull(state?.GetValue(item.EntryLongName));
    }

    [STATestMethod]
    [TestCategory("P1Regression")]
    public void RollbackNeverRemovesSomeoneElsesReplacementShortcut()
    {
        var (item, target, from, to) = Shortcut();
        var original = item.Point;
        var error = Assert.Throws<IOException>(() => StartupEntryManager.Move(item, target, _ =>
        {
            File.Move(to, Path.Combine(_folder.FullName, "moved.lnk"));
            File.WriteAllText(to, "replacement");
            throw new IOException("source removal failed");
        }));
        Assert.IsTrue(File.Exists(from));
        Assert.AreSame(original, item.Point);
        Assert.AreEqual("replacement", File.ReadAllText(to));
        Assert.Contains(original.Path, error.Message);
        Assert.Contains(target.Path, error.Message);
    }

    [TestMethod]
    [TestCategory("P1Regression")]
    public void AnIndependentlyRemovedSourceCannotCostTheOnlyRemainingCopy()
    {
        var source = Point("Source");
        var target = Point("Target");
        using var from = RegistryTools.CreateSubKeyRecursively(source.Path);
        from.SetValue(Name, Command);
        var item = Read(source);
        var error = Assert.Throws<IOException>(() => StartupEntryManager.Move(item, target, _ =>
        {
            from.DeleteValue(Name);
            throw new IOException("source disappeared");
        }));
        Assert.Contains(source.Path, error.Message);
        Assert.Contains(target.Path, error.Message);
        Assert.AreEqual(Command, Read(target).RawValue);
        Assert.AreSame(source, item.Point);
    }

    [TestMethod]
    [TestCategory("P1Regression")]
    public void RollbackChecksRegistryValueTypeAsWellAsTheRawCommand()
    {
        var source = Point("Source");
        var target = Point("Target");
        using var from = RegistryTools.CreateSubKeyRecursively(source.Path);
        from.SetValue(Name, Command, RegistryValueKind.String);
        var item = Read(source);
        using var dest = RegistryTools.CreateSubKeyRecursively(target.Path);
        var error = Assert.Throws<IOException>(() => StartupEntryManager.Move(item, target, _ =>
        {
            dest.SetValue(Name, Command, RegistryValueKind.ExpandString);
            throw new IOException("source removal failed");
        }));
        Assert.Contains(source.Path, error.Message);
        Assert.Contains(target.Path, error.Message);
        Assert.AreEqual(RegistryValueKind.ExpandString, dest.GetValueKind(Name));
        Assert.AreEqual(Command, from.GetValue(Name));
        Assert.AreSame(source, item.Point);
    }

    [STATestMethod]
    [TestCategory("P2Regression")]
    [TestCategory("BCU-18")]
    [DataRow("one")]
    [DataRow("two")]
    public void RegistryConversionCannotDiscardAShortcutWorkingDirectory(string subdirectory)
    {
        var directory = _folder.CreateSubdirectory(subdirectory).FullName;
        var (item, folder, from, to) = Shortcut(directory);
        var destination = Point("Registry");
        var original = File.ReadAllBytes(from);
        var failure = Assert.Throws<IOException>(() => StartupEntryManager.Move(item, destination));
        StringAssert.Contains(failure.Message, directory, StringComparison.OrdinalIgnoreCase);
        CollectionAssert.AreEqual(original, File.ReadAllBytes(from));
        Assert.IsTrue(item.StillExists());
        Assert.IsFalse(item.IsRegKey);
        using var key = RegistryTools.OpenRegistryKey(destination.Path);
        Assert.IsNull(key);
        StartupEntryManager.Move(item, folder);
        CollectionAssert.AreEqual(original, File.ReadAllBytes(to));
    }

    [STATestMethod]
    [TestCategory("P2Regression")]
    [TestCategory("BCU-18")]
    public void APlainShortcutWithoutAWorkingDirectoryCanStillMoveToARegistryFixture()
    {
        var (item, _, from, _) = Shortcut();
        var target = Point("Registry");
        var command = item.RawValue;
        StartupEntryManager.Move(item, target);
        Assert.IsFalse(File.Exists(from));
        Assert.AreEqual(command, Read(target).RawValue);
        Assert.IsTrue(item.IsRegKey);
    }
}
