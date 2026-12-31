#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using BulkCrapUninstaller.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BulkCrapUninstallerTests;

[TestClass]
[TestCategory("P3Regression")]
[TestCategory("BCU-41")]
public sealed class BackupFolderTests
{
    [TestMethod]
    [DataRow(2)]
    [DataRow(16)]
    public void BatchesAtTheSameInstantHaveSeparateDestinations(int count)
    {
        var root = Directory.CreateTempSubdirectory("bcu-backup-");
        try
        {
            var time = new DateTime(2026, 12, 30, 6, 5, 4, DateTimeKind.Local);
            var names = new string[count];
            Parallel.For(0, count, i => names[i] = JunkRemoveWindow.GetUniqueBackupName(time));
            Assert.AreEqual(count, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
            foreach (var name in names)
            {
                StringAssert.StartsWith(name, "BCU Backup 2026-12-30_06-05-04", StringComparison.Ordinal);
                var directory = root.CreateSubdirectory(name);
                using var stream = File.Open(Path.Combine(directory.FullName, "same.reg"), FileMode.CreateNew);
                stream.WriteByte(1);
            }
            Assert.AreEqual(count, root.GetFiles("*.reg", SearchOption.AllDirectories).Length);
        }
        finally { root.Delete(true); }
    }
}
