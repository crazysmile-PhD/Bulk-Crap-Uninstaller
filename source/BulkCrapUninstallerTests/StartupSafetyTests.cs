#nullable enable
using System;
using System.IO;
using System.Linq;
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
    private readonly string _root = @"Software\BCUStartupTests\" + Guid.NewGuid().ToString("N");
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
}
