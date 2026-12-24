using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Junk;
using UninstallTools.Junk.Containers;
using UninstallTools.Junk.Confidence;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class OrphanScanCompletenessTests
{
    [TestMethod]
    public void EachProductIsReadOnceAndLiveFilesAreNeverInspected()
    {
        var root = Directory.CreateTempSubdirectory("bcu-once-");
        try
        {
            var vendor = root.CreateSubdirectory("Company");
            var first = vendor.CreateSubdirectory("Product");
            var second = vendor.CreateSubdirectory("ProductPlus");
            var nested = first.CreateSubdirectory(@"bin\tools");
            var live = root.CreateSubdirectory(@"Other\Installed");
            var sibling = root.CreateSubdirectory(@"Other\Removed");
            File.WriteAllText(Path.Combine(nested.FullName, "component.DLL"), "fixture");
            for (var index = 0; index < 101; index++)
                File.WriteAllText(Path.Combine(second.FullName, $"item{index}.txt"), "fixture");
            var inventory = new ApplicationUninstallerEntry { InstallLocation = live.FullName };
            var scanner = new ProgramFilesOrphans([]);
            scanner.Setup([inventory]);
            var opened = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var candidates = scanner.FindAllJunk([root], directory =>
            {
                Assert.AreNotEqual(live.FullName, directory.FullName);
                Assert.IsTrue(opened.Add(directory.FullName), directory.FullName);
            }).OfType<FileSystemJunk>().ToDictionary(item => item.Path.FullName);
            CollectionAssert.AreEquivalent(new[] { first.FullName, second.FullName, sibling.FullName }, candidates.Keys.ToArray());
            Assert.IsTrue(opened.Contains(nested.FullName));
            Assert.IsTrue(candidates[first.FullName].Confidence.Contains(ConfidenceRecords.ExecutablesArePresent));
            Assert.IsTrue(candidates[second.FullName].Confidence.Contains(ConfidenceRecords.ManyFilesArePresent));
            Assert.IsTrue(candidates[sibling.FullName].Confidence.Contains(ConfidenceRecords.IsEmptyFolder));
        }
        finally { root.Delete(true); }
    }

    [TestMethod]
    public void EquivalentRootPathsAreReadOnceAndRelativeRootsAreRejected()
    {
        var root = Directory.CreateTempSubdirectory("bcu-roots-");
        try
        {
            var errors = new List<Exception>();
            var roots = UninstallToolsGlobalConfig.GetProgramFilesDirectories(
                [root.FullName, root.FullName.ToUpperInvariant(), Path.Combine(root.FullName, "."), "relative"], errors.Add);
            Assert.AreEqual(1, roots.Count(x => x.FullName.Equals(root.FullName, StringComparison.OrdinalIgnoreCase)));
            Assert.IsTrue(errors.Any(error => error.Message.Contains("relative", StringComparison.Ordinal)));
        }
        finally { root.Delete(true); }
    }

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
                scanner.FindAllJunk(new[] { root }, directory => { if (directory != root) throw cancellation; }).ToArray());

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

            var results = scanner.FindAllJunk(new[] { root }, directory =>
            {
                if (directory.FullName == blocked.FullName) throw new UnauthorizedAccessException("Synthetic access denial");
            }).OfType<FileSystemJunk>().ToArray();

            Assert.HasCount(1, errors);
            StringAssert.Contains(errors[0].Message, blocked.FullName, StringComparison.OrdinalIgnoreCase);
            Assert.IsTrue(results.Any(item => string.Equals(item.Path.FullName, healthy.FullName, StringComparison.OrdinalIgnoreCase)),
                "One unreadable child must not suppress other candidates in the same root.");
        }
        finally { root.Delete(true); }
    }
}
