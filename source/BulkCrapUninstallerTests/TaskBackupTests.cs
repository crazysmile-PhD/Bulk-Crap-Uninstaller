#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Klocman;
using Klocman.Tools;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools.Startup.Task;

namespace BulkCrapUninstallerTests;

[TestClass]
[TestCategory("P1Regression")]
public sealed class TaskBackupTests
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("bcu-task-backups-");

    [TestCleanup]
    public void Cleanup() => _folder.Delete(true);

    private void Backup(string name, string version)
    {
        var task = new TaskRegistration(name, $"<Task>{version}</Task>", true);
        new TaskEntry(task, new ProcessStartCommand(@"C:\Fixture\unused.exe", "")).CreateBackup(_folder.FullName);
    }

    [TestMethod]
    [DataRow("Example", "Example")]
    [DataRow("A?B", "A*B")]
    [DataRow("Example", "example")]
    public void RepeatedAndCollidingBackupsPreserveEveryVersion(string first, string second)
    {
        Backup(first, "first");
        var original = _folder.GetFiles("*.xml").Single().FullName;
        var initial = File.ReadAllBytes(original);
        Backup(second, "second");
        Backup(first, "third");
        CollectionAssert.AreEqual(initial, File.ReadAllBytes(original));
        var texts = _folder.GetFiles().Select(file => File.ReadAllText(file.FullName)).ToArray();
        CollectionAssert.AreEquivalent((string[])["<Task>first</Task>", "<Task>second</Task>", "<Task>third</Task>"], texts);
    }

    [TestMethod]
    public void ConcurrentBackupsNeverReplaceOneAnother()
    {
        var versions = Enumerable.Range(0, 8).Select(_ => Guid.NewGuid().ToString("N")).ToArray();
        Parallel.ForEach(versions, version => Backup("Same", version));
        var files = _folder.GetFiles("*.xml");
        Assert.HasCount(versions.Length, files);
        CollectionAssert.AreEquivalent(versions.Select(value => $"<Task>{value}</Task>").ToArray(),
            files.Select(file => File.ReadAllText(file.FullName)).ToArray());
        Assert.HasCount(versions.Length, _folder.GetFiles());
    }

    [TestMethod]
    public void FailedBackupLeavesOnlyThePreviousDefinition()
    {
        Backup("Example", "first");
        var original = _folder.GetFiles().Single().FullName;
        var bytes = File.ReadAllBytes(original);
        Assert.ThrowsExactly<IOException>(() => LocalFile.CreateUnique(original, stream =>
        {
            stream.WriteByte(1);
            throw new IOException("incomplete definition");
        }));
        Assert.HasCount(1, _folder.GetFiles());
        CollectionAssert.AreEqual(bytes, File.ReadAllBytes(original));
    }

    [TestMethod]
    public void TruncatedTaskNamesStillProduceDistinctBackups()
    {
        var prefix = new string('長', 250);
        Backup(prefix + "a", "one");
        Backup(prefix + "b", "two");
        Assert.HasCount(2, _folder.GetFiles("*.xml"));
    }
}
