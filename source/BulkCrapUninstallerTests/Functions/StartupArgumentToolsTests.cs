using System;
using System.IO;
using BulkCrapUninstaller.Functions.Tools;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BulkCrapUninstallerTests.Functions
{
    [TestClass]
    public sealed class StartupArgumentToolsTests
    {
        [TestMethod]
        public void GetStartupUninstallListPathReturnsNullWhenThereAreNoArguments()
        {
            var result = StartupArgumentTools.GetStartupUninstallListPath([]);

            Assert.IsNull(result);
        }

        [TestMethod]
        public void GetStartupUninstallListPathReturnsNullForNonBculArgument()
        {
            var result = StartupArgumentTools.GetStartupUninstallListPath(["BCUninstaller.exe", "/setup"]);

            Assert.IsNull(result);
        }

        [TestMethod]
        public void GetStartupUninstallListPathReturnsNullForMissingBculFile()
        {
            var result = StartupArgumentTools.GetStartupUninstallListPath(["BCUninstaller.exe", @"C:\missing\Default.bcul"]);

            Assert.IsNull(result);
        }

        [TestMethod]
        public void GetStartupUninstallListPathReturnsExistingBculPath()
        {
            var tempPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".bcul");

            try
            {
                File.WriteAllText(tempPath, "<UninstallList />");

                var result = StartupArgumentTools.GetStartupUninstallListPath(["BCUninstaller.exe", tempPath]);

                Assert.AreEqual(tempPath, result);
            }
            finally
            {
                if (File.Exists(tempPath))
                    File.Delete(tempPath);
            }
        }
    }
}
