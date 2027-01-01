#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;

namespace BulkCrapUninstallerTests;

[TestClass]
[TestCategory("RefactorRegression")]
[TestCategory("BCU-88")]
public sealed class InventorySourceSnapshotTests
{
    private static ApplicationDiscoveryOptions Options(IReadOnlyCollection<string> roots) => new()
    {
        ScanSteam = false, ScanOculus = false, ScanStoreApps = false, CustomProgramFiles = roots
    };

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void CallerCannotMoveProtectionDuringOrAfterDiscovery(bool during)
    {
        var root = CleanupFixture.Create("bcu-library-");
        try
        {
            var library = root.CreateSubdirectory("Library").FullName;
            var other = root.CreateSubdirectory("Other").FullName;
            var entry = new ApplicationUninstallerEntry
            {
                DisplayName = "Fixture", InstallLocation = library, UninstallerKind = UninstallerType.SimpleDelete
            };
            string[] input = [library];
            var scan = InventorySnapshot.Discover(Options(input), root.FullName, _ =>
            {
                if (during) input[0] = other;
                return [entry];
            });
            if (!during) input[0] = other;
            foreach (var snapshot in new[] { scan, scan.IncludingPickedApplications([]) })
            {
                Assert.IsTrue(snapshot.CanClean);
                Assert.IsFalse(snapshot.CanRemoveFolders([entry]));
                Assert.IsTrue(snapshot.Matches(Options([library.ToUpperInvariant()])));
                Assert.IsFalse(snapshot.Matches(Options(input)));
                if (snapshot.CustomProgramFiles is IList<string> folders)
                    Assert.Throws<NotSupportedException>(() => folders[0] = other);
                Assert.IsFalse(snapshot.CanRemoveFolders([entry]));
            }

            var next = InventorySnapshot.Discover(Options(input), root.FullName, _ => [entry]);
            Assert.IsTrue(next.Matches(Options([other])));
            Assert.IsTrue(next.CanRemoveFolders([entry]));
        }
        finally { root.Delete(true); }
    }
}
