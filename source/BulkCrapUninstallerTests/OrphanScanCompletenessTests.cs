using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Junk;
using UninstallTools.Junk.Containers;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class OrphanScanCompletenessTests
{
    [TestMethod]
    public void RootDiscoveryReportsAFileButIgnoresMissingDirectories()
    {
        var root = Directory.CreateTempSubdirectory("bcu-orphan-roots-");
        try
        {
            var file = Path.Combine(root.FullName, "not-a-directory.txt");
            var missing = Path.Combine(root.FullName, "missing-directory");
            File.WriteAllText(file, "fixture");
            var errors = new List<Exception>();

            var roots = UninstallToolsGlobalConfig.GetProgramFilesDirectories(new[] { file, missing }, errors.Add);

            Assert.IsTrue(errors.Any(error => error.Message.Contains(file, StringComparison.OrdinalIgnoreCase)),
                "An invalid program-files root must be reported.");
            Assert.IsFalse(errors.Any(error => error.Message.Contains(missing, StringComparison.OrdinalIgnoreCase)),
                "A missing optional directory is not an access failure.");
            Assert.IsFalse(roots.Any(directory => string.Equals(directory.FullName, file, StringComparison.OrdinalIgnoreCase)));
        }
        finally { root.Delete(true); }
    }

    [TestMethod]
    public void OccupiedParentsAreExcludedWithoutHidingUnrelatedSiblings()
    {
        var root = Directory.CreateTempSubdirectory("bcu-occupied-");
        try
        {
            var vendor = root.CreateSubdirectory("Vendor");
            var product = vendor.CreateSubdirectory("Product");
            var sibling = vendor.CreateSubdirectory("ProductPlus");
            var shared = root.CreateSubdirectory("Shared");
            var tools = shared.CreateSubdirectory("Tools");
            File.WriteAllText(Path.Combine(vendor.FullName, "shared.txt"), "fixture");
            var app = new ApplicationUninstallerEntry
            {
                InstallLocation = product.FullName.ToUpperInvariant(),
                UninstallerLocation = Path.Combine(shared.FullName, ".", tools.Name) + Path.DirectorySeparatorChar
            };
            var errors = new List<Exception>();
            var scanner = new ProgramFilesOrphans(Array.Empty<string>(), errors.Add);
            scanner.Setup(new[] { app });
            errors.Clear();

            var matches = scanner.FindAllJunk(new[] { root }).OfType<FileSystemJunk>().ToArray();

            Assert.HasCount(0, errors);
            Assert.HasCount(1, matches);
            Assert.AreEqual(sibling.FullName, matches[0].Path.FullName);
        }
        finally { root.Delete(true); }
    }

    [TestMethod]
    public void PreviouslyDiscoveredRootDisappearingDuringScanIsReported()
    {
        var root = Directory.CreateTempSubdirectory("bcu-orphan-test-");
        try
        {
            var discovered = root.CreateSubdirectory("discovered");
            var errors = new List<Exception>();
            var scanner = new ProgramFilesOrphans(Array.Empty<string>(), errors.Add);
            scanner.Setup(Array.Empty<ApplicationUninstallerEntry>());
            errors.Clear();
            discovered.Delete();

            var results = scanner.FindAllJunk(new[] { discovered }).ToArray();

            Assert.HasCount(0, results);
            Assert.HasCount(1, errors);
            StringAssert.Contains(errors[0].Message, discovered.FullName, StringComparison.OrdinalIgnoreCase);
        }
        finally { root.Delete(true); }
    }

    [TestMethod]
    public void CancellationDuringChildScanIsNotReportedAsAReadError()
    {
        var root = Directory.CreateTempSubdirectory("bcu-orphan-test-");
        try
        {
            root.CreateSubdirectory("product");
            var cancellation = new OperationCanceledException();
            var errors = new List<Exception>();
            var scanner = new ProgramFilesOrphans(Array.Empty<string>(), errors.Add);
            scanner.Setup(Array.Empty<ApplicationUninstallerEntry>());
            errors.Clear();

            var error = Assert.Throws<OperationCanceledException>(() =>
                scanner.FindAllJunk(new[] { root }, null, (_, _) => throw cancellation).ToArray());

            Assert.AreSame(cancellation, error);
            Assert.HasCount(0, errors);
        }
        finally { root.Delete(true); }
    }

    [TestMethod]
    public void UnreadableRootIsReportedAndOtherRootsAreStillScanned()
    {
        var root = Directory.CreateTempSubdirectory("bcu-orphan-test-");
        try
        {
            var healthyRoot = root.CreateSubdirectory("healthy");
            var candidate = healthyRoot.CreateSubdirectory("FictionalProduct");
            File.WriteAllText(Path.Combine(candidate.FullName, "data.txt"), "fixture");
            var blockedRoot = root.CreateSubdirectory("blocked");
            var errors = new List<Exception>();
            var scanner = new ProgramFilesOrphans(Array.Empty<string>(), errors.Add);
            scanner.Setup(Array.Empty<ApplicationUninstallerEntry>());
            errors.Clear();

            var results = scanner.FindAllJunk(new[] { blockedRoot, healthyRoot }, directory =>
            {
                if (directory.FullName == blockedRoot.FullName) throw new UnauthorizedAccessException("Synthetic access denial");
                return directory.GetDirectories();
            }).OfType<FileSystemJunk>().ToArray();

            Assert.HasCount(1, errors);
            StringAssert.Contains(errors[0].Message, blockedRoot.FullName, StringComparison.OrdinalIgnoreCase);
            Assert.IsTrue(results.Any(item => string.Equals(item.Path.FullName, candidate.FullName, StringComparison.OrdinalIgnoreCase)),
                "An inaccessible root must not suppress results from other roots.");
        }
        finally { root.Delete(true); }
    }

    [TestMethod]
    public void UnreadableChildIsReportedAndSiblingsAreStillScanned()
    {
        var root = Directory.CreateTempSubdirectory("bcu-orphan-test-");
        try
        {
            var blocked = root.CreateSubdirectory("blocked-product");
            var healthy = root.CreateSubdirectory("healthy-product");
            File.WriteAllText(Path.Combine(healthy.FullName, "data.txt"), "fixture");
            var errors = new List<Exception>();
            var scanner = new ProgramFilesOrphans(Array.Empty<string>(), errors.Add);
            scanner.Setup(Array.Empty<ApplicationUninstallerEntry>());
            errors.Clear();

            var results = scanner.FindAllJunk(new[] { root }, null, (directory, search) =>
            {
                if (directory.FullName == blocked.FullName) throw new UnauthorizedAccessException("Synthetic access denial");
                return directory.GetFiles("*", search);
            }).OfType<FileSystemJunk>().ToArray();

            Assert.HasCount(1, errors);
            StringAssert.Contains(errors[0].Message, blocked.FullName, StringComparison.OrdinalIgnoreCase);
            Assert.IsTrue(results.Any(item => string.Equals(item.Path.FullName, healthy.FullName, StringComparison.OrdinalIgnoreCase)),
                "One unreadable child must not suppress other candidates in the same root.");
        }
        finally { root.Delete(true); }
    }
}
