#nullable enable
using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Junk;
using UninstallTools.Junk.Containers;

namespace BulkCrapUninstallerTests;

[TestClass]
[TestCategory("P2Regression")]
[TestCategory("BCU-35")]
public sealed class BatchCleanupHistoryTests
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("bcu-rescan-");

    [TestCleanup]
    public void Cleanup() => _root.Delete(true);

    private sealed class Scanner : IJunkSource { public string CategoryName => "scanner"; }
    private sealed class OtherScanner : IJunkSource { public string CategoryName => "other"; }
    private sealed class Candidate(FileInfo path, ApplicationUninstallerEntry app, IJunkSource? source,
        bool cancel) : FileSystemJunk(path, app, source)
    {
        internal override void Delete()
        {
            if (cancel) throw new OperationCanceledException();
            throw new IOException("simulated failure");
        }
    }

    [TestMethod]
    [DataRow(true, false)]
    [DataRow(true, true)]
    [DataRow(false, false)]
    [DataRow(false, true)]
    public void RescanSuppressesOnlyAttemptsAtTheSameFileVersionAndSource(bool scanner, bool cancel)
    {
        var path = Path.Combine(_root.FullName, "fixture.log");
        var next = Path.Combine(_root.FullName, "next.log");
        File.WriteAllText(path, "original");
        File.WriteAllText(next, "unstarted");
        var app = new ApplicationUninstallerEntry { DisplayName = "Fixture" };
        var source = new InventorySnapshot([app], true);
        var history = new BatchCleanupHistory();
        Candidate Scan(string filename) => new(new FileInfo(filename), app, scanner ? new Scanner() : null, cancel);
        var original = Scan(path);
        var deferred = Scan(next);
        var first = new CleanupReview(source, _ => [original, deferred], history);
        Assert.IsTrue(first.TryBeginRemoval(source, [original, deferred], () => { }));
        if (cancel) Assert.Throws<OperationCanceledException>(() => first.Process(original));
        else Assert.Throws<IOException>(() => first.Process(original));
        var same = Scan(path);
        var different = new Candidate(new FileInfo(path), app, new OtherScanner(), false);
        var again = new CleanupReview(source, _ => [original, same, Scan(next), different], history);
        Assert.HasCount(2, again.Candidates);
        Assert.IsTrue(history.Contains(same));
        Assert.IsFalse(history.Contains(different));
        Assert.IsFalse(history.Contains(deferred));
        Assert.HasCount(1, new CleanupReview(source, _ => [same]).Candidates);
        File.WriteAllText(path, "a longer new version");
        Assert.IsFalse(history.Contains(Scan(path)));
        File.Move(path, Path.Combine(_root.FullName, "old.log"));
        File.WriteAllText(path, "original");
        Assert.HasCount(1, new CleanupReview(source, _ => [Scan(path)], history).Candidates);
    }

    [TestMethod]
    public void ARescannedRegistryValueRequiresTheSameNameTypeAndData()
    {
        var path = $@"Software\BCU.History.{Guid.NewGuid():N}";
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(path, true,
                Microsoft.Win32.RegistryOptions.Volatile);
            key.SetValue("A", "original");
            key.SetValue("B", "original");
            var app = new ApplicationUninstallerEntry { DisplayName = "Fixture" };
            RegistryValueJunk Scan(string name) => new(key.Name, name, app, new Scanner());
            var history = new BatchCleanupHistory();
            var item = Scan("A");
            history.Record(item, RegistryReview.Capture(item));
            Assert.IsTrue(history.Contains(Scan("A")));
            Assert.IsFalse(history.Contains(Scan("B")));
            key.SetValue("A", "changed");
            Assert.IsFalse(history.Contains(Scan("A")));
        }
        finally { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(path, false); }
    }

    private sealed class Startup : UninstallTools.Startup.StartupEntryBase
    {
        internal Startup(string command)
        {
            Command = command;
            ParentLongName = "fixture";
            EntryLongName = "example";
        }
        public override bool Disabled { get; set; }
        internal override void DeleteCore() => Assert.Fail();
        public override bool StillExists() => true;
        public override void CreateBackup(string backupPath) => Assert.Fail();
    }

    [TestMethod]
    public void AChangedStartupCommandCanBeReviewedAgain()
    {
        var app = new ApplicationUninstallerEntry { DisplayName = "Fixture" };
        StartupJunkNode Scan(string command) => new(new Startup(command), app, new Scanner());
        var history = new BatchCleanupHistory();
        history.Record(Scan("fixture1"));
        Assert.IsTrue(history.Contains(Scan("fixture1")));
        Assert.IsFalse(history.Contains(Scan("fixture2")));
    }
}
