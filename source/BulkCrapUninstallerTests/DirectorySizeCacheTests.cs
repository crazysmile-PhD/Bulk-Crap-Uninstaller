using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Klocman;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class DirectorySizeCacheTests
{
    [TestMethod]
    public void CountsNestedAndHiddenFilesOncePerScanIncludingConcurrentRequests()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var child = root.CreateSubdirectory("資料");
            var hidden = Path.Combine(child.FullName, "a");
            File.WriteAllBytes(hidden, new byte[1700]);
            File.SetAttributes(hidden, FileAttributes.Hidden);
            File.WriteAllBytes(Path.Combine(root.FullName, "b"), new byte[700]);
            var sizes = new DirectorySizeCache(default);
            Parallel.For(0, 12, _ => Assert.AreEqual(2400L, sizes.GetBytes(root.FullName)));
            File.SetAttributes(hidden, FileAttributes.Normal);
            File.WriteAllBytes(hidden, new byte[800]);
            Assert.AreEqual(2400L, sizes.GetBytes(root.FullName + Path.DirectorySeparatorChar));
            Assert.AreEqual(1500L, new DirectorySizeCache(default).GetBytes(root.FullName));
        }
        finally { root.Delete(true); }
    }

    [TestMethod]
    public void ExcessiveDepthNeverProducesAPartialSizeOrDeletionPlan()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var child = root;
            for (var i = 0; i < ScanBudget.MaxDepth; i++) child = child.CreateSubdirectory("d");
            File.WriteAllBytes(Path.Combine(child.FullName, "file"), [1, 2]);
            Assert.AreEqual(2L, new DirectorySizeCache(default).GetBytes(root.FullName));
            child.CreateSubdirectory("extra");
            Assert.IsNull(new DirectorySizeCache(default).GetBytes(root.FullName));
            Assert.Throws<IOException>(() => FolderRemoval.Review(root.FullName));
            Assert.IsTrue(File.Exists(Path.Combine(child.FullName, "file")));
        }
        finally { root.Delete(true); }
    }

    [TestMethod]
    public void ASharedLimitProtectsAgainstMultipleWideFoldersInOnePass()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var first = root.CreateSubdirectory("first");
            var second = root.CreateSubdirectory("second");
            File.WriteAllBytes(Path.Combine(first.FullName, "data"), [1]);
            File.WriteAllBytes(Path.Combine(second.FullName, "data"), [2]);
            var sizes = new DirectorySizeCache(default, new ScanBudget(1));
            Assert.AreEqual(1L, sizes.GetBytes(first.FullName));
            Assert.IsNull(sizes.GetBytes(second.FullName));
            var budget = new ScanBudget(2);
            _ = FolderRemoval.Review(first.FullName, budget: budget);
            Assert.Throws<IOException>(() => FolderRemoval.Review(second.FullName, budget: budget));
            Assert.IsTrue(File.Exists(Path.Combine(second.FullName, "data")));
        }
        finally { root.Delete(true); }
    }

    [TestMethod]
    public void InvalidFoldersAndCancellationDoNotReportZeroBytes()
    {
        var sizes = new DirectorySizeCache(default);
        Assert.IsNull(sizes.GetBytes("relative"));
        Assert.IsNull(sizes.GetBytes(@"\\server\share\app"));
        Assert.IsNull(sizes.GetBytes(Path.GetPathRoot(Path.GetTempPath())!));
        Assert.IsNull(sizes.GetBytes(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))));
        var stopped = new DirectorySizeCache(new CancellationToken(true));
        Assert.Throws<OperationCanceledException>(() => stopped.GetBytes(Path.GetTempPath()));
    }
}
