using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Junk;
using UninstallTools.Junk.Containers;
using UninstallTools.Junk.Finders.Drive;

namespace BulkCrapUninstallerTests
{
    [TestClass]
    public sealed class JunkScannerIsolationTests
    {
        [TestMethod]
        public void AllDirectorySourcesRespectRootsAndOtherApplications()
        {
            var target = new ApplicationUninstallerEntry { DisplayName = "Removed" };
            var installed = new ApplicationUninstallerEntry
            {
                InstallLocation = @"C:\FictionalApps\Foo\bin",
                UninstallerLocation = @"C:\FictionalApps\Shared"
            };
            var source = new InstallLocationScanner(Array.Empty<string>());
            const string sibling = @"C:\FictionalApps\FooPlus";
            var scanner = new CandidateScanner();
            foreach (var path in new[] { @"C:\", @"C:\FictionalApps\Foo", @"C:\FictionalApps\Shared", sibling })
                scanner.Items.Add(new FileSystemJunk(new DirectoryInfo(path), target, source));

            var results = JunkManager.FindJunk(new[] { target }, new[] { target, installed }, _ => { },
                [scanner], error => Assert.Fail(error.Message)).ToList();

            Assert.HasCount(1, results);
            Assert.AreEqual(sibling, results[0].GetDisplayName());
        }

        [TestMethod]
        public void InvalidSearchRootIsReportedButMissingOptionalRootIsIgnored()
        {
            var root = Directory.CreateTempSubdirectory("bcu-junk-roots-");
            try
            {
                var file = Path.Combine(root.FullName, "fixture.txt");
                File.WriteAllText(file, "fixture");
                var missing = Path.Combine(root.FullName, "missing");
                var target = new ApplicationUninstallerEntry { DisplayName = "FictionalProductAlpha" };
                var healthy = root.CreateSubdirectory(target.DisplayName);
                var errors = new List<Exception>();
                var scanners = new[] { new CommonDriveJunkScanner(new[] { file }),
                    new CommonDriveJunkScanner(new[] { missing, root.FullName }) };

                var results = JunkManager.FindJunk(new[] { target }, new[] { target }, _ => { }, scanners, errors.Add).ToList();

                Assert.HasCount(1, errors);
                StringAssert.Contains(errors[0].Message, file, StringComparison.OrdinalIgnoreCase);
                Assert.HasCount(1, results);
                Assert.AreEqual(healthy.FullName, results[0].GetDisplayName());
            }
            finally { root.Delete(true); }
        }

        [TestMethod]
        public void SeparateScannersKeepTheirOwnSearchRoots()
        {
            var rootA = Directory.CreateTempSubdirectory("bcu-root-a-");
            var rootB = Directory.CreateTempSubdirectory("bcu-root-b-");
            var itemA = rootA.CreateSubdirectory("FictionalProductAlpha");
            var itemB = rootB.CreateSubdirectory("FictionalProductAlpha");
            try
            {
                var app = new ApplicationUninstallerEntry { DisplayName = "FictionalProductAlpha", Publisher = "Example" };
                var first = new CommonDriveJunkScanner(new[] { rootA.FullName });
                var second = new CommonDriveJunkScanner(new[] { rootB.FullName });
                first.Setup(new[] { app });
                second.Setup(new[] { app });

                var firstPaths = first.FindJunk(app).OfType<FileSystemJunk>().Select(x => x.Path.FullName).ToArray();
                var secondPaths = second.FindJunk(app).OfType<FileSystemJunk>().Select(x => x.Path.FullName).ToArray();

                CollectionAssert.AreEqual(new[] { itemA.FullName }, firstPaths);
                CollectionAssert.AreEqual(new[] { itemB.FullName }, secondPaths);
            }
            finally
            {
                itemA.Delete();
                itemB.Delete();
                rootA.Delete();
                rootB.Delete();
            }
        }
    }
}
