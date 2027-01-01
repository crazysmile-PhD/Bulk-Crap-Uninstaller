#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Klocman.Tools;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Win32;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Junk;
using UninstallTools.Junk.Containers;
using UninstallTools.Startup;
using UninstallTools.Startup.Normal;
using UninstallTools.Startup.Service;
using UninstallTools.Startup.Task;

namespace BulkCrapUninstallerTests;

[STATestClass]
[TestCategory("ReauditRegression")]
[TestCategory("BCU-75")]
public sealed class StartupHistoryVersionTests
{
    private readonly BatchCleanupHistory _history = new();
    private readonly ApplicationUninstallerEntry _app = new() { DisplayName = "Fixture" };

    private sealed class Scanner : IJunkSource { public string CategoryName => "scanner"; }
    private sealed class OtherScanner : IJunkSource { public string CategoryName => "other"; }

    private sealed class Candidate(StartupEntryBase entry, ApplicationUninstallerEntry app, IJunkSource source)
        : StartupJunkNode(entry, app, source)
    {
        internal override void Delete() => throw new IOException("Simulated failure");
    }

    private Candidate Scan(StartupEntryBase entry) => new(entry, _app, new Scanner());

    [TestMethod]
    [DataRow("same")]
    [DataRow("replacement")]
    [DataRow("working directory")]
    [DataRow("command")]
    [DataRow("timestamp")]
    public void RescanSkipsOnlyTheAttemptedShortcutVersion(string change)
    {
        var root = Directory.CreateTempSubdirectory("bcu-startup-scan-");
        try
        {
            var folder = root.CreateSubdirectory("fixture-list").FullName;
            var install = root.CreateSubdirectory("fixture-app").FullName;
            _app.InstallLocation = install;
            var marker = Path.Combine(install, "app.txt");
            var other = Path.Combine(install, "other.txt");
            var path = Path.Combine(folder, "Example.lnk");
            File.WriteAllText(marker, "");
            File.WriteAllText(other, "");
            Link(path, install, marker);
            Link(Path.Combine(folder, "Later.lnk"), install, other);
            var point = StartupPointData.Folder(false, folder) with
            {
                ApprovalPath = $@"HKEY_CURRENT_USER\Software\BCU.Missing.{Guid.NewGuid():N}"
            };

            StartupEntry[] Read()
            {
                var entries = StartupEntryFactory.Read([point], error => throw error);
                StartupManager.AssignStartupEntries([_app], entries, []);
                Assert.HasCount(2, entries);
                Assert.IsTrue(entries.All(entry => entry.StillExists() && entry.BelongsTo(_app)));
                return entries.OrderBy(entry => entry.EntryLongName, StringComparer.Ordinal).ToArray();
            }

            var source = new InventorySnapshot([_app], true);
            var before = Read();
            var original = Scan(before[0]);
            var deferred = Scan(before[1]);
            var first = new CleanupReview(source, _ => [original, deferred], _history);
            Assert.IsTrue(first.TryBeginRemoval(source, [original, deferred], () => { }));
            Assert.Throws<IOException>(() => first.Process(original));
            Assert.IsTrue(_history.Contains(original));
            Assert.IsFalse(_history.Contains(deferred));
            Assert.IsFalse(_history.Contains(new Candidate(before[0], _app, new OtherScanner())));

            if (change == "timestamp")
                File.SetLastWriteTimeUtc(path, File.GetLastWriteTimeUtc(path).AddSeconds(-60));
            else if (change != "same")
            {
                var replacement = Path.Combine(root.FullName, "replacement.lnk");
                Link(replacement, change == "working directory" ? root.FullName : install,
                    change == "command" ? other : marker);
                File.Move(replacement, path, true);
            }

            var after = Read();
            Assert.AreEqual(change == "working directory" ? root.FullName : install,
                WindowsTools.ReadStartupShortcut(path).WorkingDirectory, true);
            Assert.AreEqual(change != "command", before[0].Command == after[0].Command);
            Assert.AreEqual(change is "same" or "timestamp", before[0].Shortcut?.FileId == after[0].Shortcut?.FileId);
            Assert.AreEqual(change == "same", before[0].StillExists());
            var candidate = Scan(after[0]);
            var later = Scan(after[1]);
            var next = new CleanupReview(source, _ => [candidate, later], _history);
            Assert.AreEqual(change == "same", _history.Contains(candidate));
            Assert.HasCount(change == "same" ? 1 : 2, next.Candidates);
            Assert.IsTrue(next.Candidates.Contains(later));
            Assert.HasCount(2, new CleanupReview(source, _ => [candidate, later]).Candidates);
        }
        finally { root.Delete(true); }
    }

    // Only inert text markers in the temporary fixture. No system startup folders.
    private static void Link(string path, string workingDirectory, string marker)
    {
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true)!)!;
        try
        {
            dynamic link = shell.CreateShortcut(path);
            try
            {
                link.TargetPath = marker;
                link.WorkingDirectory = workingDirectory;
                link.Save();
            }
            finally { Marshal.ReleaseComObject(link); }
        }
        finally { Marshal.ReleaseComObject(shell); }
    }

    [TestMethod]
    public void RegistryHistoryComparesApprovalBytesAndValueTypesByValue()
    {
        Candidate Read(byte[] bytes, RegistryValueKind kind = RegistryValueKind.String) =>
            Scan(new StartupEntry(StartupPointData.Registry(false), "name", @"C:\Fixture\app.exe", kind, bytes));

        var bytes = new byte[] { 2, 1 };
        var recorded = Read(bytes);
        _history.Record(recorded);
        bytes[1] = 4;
        Assert.IsTrue(_history.Contains(Read([2, 1])));
        Assert.IsFalse(_history.Contains(recorded));
        Assert.IsFalse(_history.Contains(Read([2, 4])));
        Assert.IsFalse(_history.Contains(Read([2, 1], RegistryValueKind.ExpandString)));
    }

    [TestMethod]
    public void TasksAndServicesRequireEquivalentRegistrations()
    {
        const string command = @"C:\Fixture\app.exe";
        Candidate Task(TaskRegistration registration) => Scan(new TaskEntry(registration, new ProcessStartCommand(command, "")));
        Candidate Service(ServiceRegistration registration) => Scan(new ServiceEntry(registration));

        var task = new TaskRegistration("fixture", "<Task />", true);
        var service = new ServiceRegistration("fixture", "Fixture", ServiceHost.Own, command, StartMode.Automatic, "A");
        _history.Record(Task(task));
        _history.Record(Service(service));
        Assert.IsTrue(_history.Contains(Task(task with { })));
        Assert.IsTrue(_history.Contains(Service(service with { })));
        Assert.IsFalse(_history.Contains(Task(task with { Xml = "<Task><Settings /></Task>" })));
        Assert.IsFalse(_history.Contains(Task(task with { Enabled = false })));
        Assert.IsFalse(_history.Contains(Service(service with { Account = "B" })));
        Assert.IsFalse(_history.Contains(Service(service with { Start = StartMode.Manual })));
    }
}
