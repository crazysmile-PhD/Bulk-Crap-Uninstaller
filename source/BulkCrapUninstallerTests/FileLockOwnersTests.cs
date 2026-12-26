#nullable enable
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using BulkCrapUninstaller.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class FileLockOwnersTests
{
    [TestMethod]
    public void OnlyTheOwnerOfTheLockedFileIsOfferedAndClosingItReleasesTheFile()
    {
        var root = Directory.CreateTempSubdirectory("bcu-lock-");
        try
        {
            var file = Path.Combine(root.CreateSubdirectory("Data").FullName, "open.db");
            var other = root.CreateSubdirectory("Other");
            var command = DiscoveryQueryProbe.Start("hold-file");
            command.Environment["BCU_QUERY_MARKER"] = file;
            command.CreateNoWindow = true;
            using var child = Process.Start(command) ?? throw new IOException("Cannot start the lock fixture.");
            try
            {
                Assert.IsTrue(SpinWait.SpinUntil(() => File.Exists(file), TimeSpan.FromSeconds(10)));
                Assert.Throws<IOException>(() => File.Delete(file));
                var expected = RunningApplications.Instance.Capture(child);
                Assert.IsEmpty(FileLockOwners.Find([other.FullName], CancellationToken.None));
                Assert.IsEmpty(FileLockOwners.Find([Path.GetTempPath()], CancellationToken.None));
                var owners = RunningApplications.Find([root.FullName + Path.DirectorySeparatorChar], false,
                    CancellationToken.None);
                var active = owners.Single(owner => owner.Id == child.Id);
                Assert.AreEqual(expected, active);
                Assert.Contains(expected, FileLockOwners.Find([file], CancellationToken.None));
                Assert.IsFalse(child.HasExited);
                if (child.SessionId == 0)
                {
                    Assert.IsFalse(active.TryForceClose());
                    child.Kill();
                }
                else Assert.IsTrue(active.TryForceClose());
                Assert.IsTrue(child.WaitForExit(5000));
                Assert.IsEmpty(FileLockOwners.Find([root.FullName], CancellationToken.None));
                File.Delete(file);
                Assert.IsFalse(File.Exists(file));
            }
            finally
            {
                if (!child.HasExited) child.Kill();
                child.WaitForExit(5000);
            }
        }
        finally { root.Delete(true); }
    }

    [TestMethod]
    public void CancelledScansDoNotStartAQuery()
    {
        Assert.ThrowsExactly<OperationCanceledException>(() =>
            FileLockOwners.Find([], new CancellationToken(true)));
    }
}
