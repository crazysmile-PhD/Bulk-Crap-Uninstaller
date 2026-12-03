using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Junk.Containers;
using UninstallTools.Junk.Finders.Drive;

namespace BulkCrapUninstallerTests
{
    [TestClass]
    public class JunkScannerIsolationTests
    {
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
