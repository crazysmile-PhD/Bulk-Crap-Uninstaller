using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;

namespace BulkCrapUninstallerTests
{
    [TestClass]
    public class ApplicationEntryMergerTests
    {
        [TestMethod]
        public void ExistingUninstallerKeepsItsKindAndCommandsWhenAnotherEntryIsMerged()
        {
            var target = new ApplicationUninstallerEntry
            {
                UninstallerKind = UninstallerType.Msiexec,
                UninstallString = @"C:\First\uninstall.exe",
                QuietUninstallString = @"C:\First\uninstall.exe /quiet"
            };
            var source = new ApplicationUninstallerEntry
            {
                UninstallerKind = UninstallerType.Nsis,
                UninstallString = @"C:\Other\uninstall.exe",
                QuietUninstallString = @"C:\Other\uninstall.exe /S",
                Publisher = "Publisher"
            };

            ApplicationEntryMerger.CopyMissingInformation(target, source);

            Assert.AreEqual(UninstallerType.Msiexec, target.UninstallerKind);
            Assert.AreEqual(@"C:\First\uninstall.exe", target.UninstallString);
            Assert.AreEqual(@"C:\First\uninstall.exe /quiet", target.QuietUninstallString);
            Assert.AreEqual(@"C:\First\uninstall.exe", target.UninstallerFullFilename);
            Assert.AreEqual(@"C:\First", target.UninstallerLocation);
            Assert.AreEqual("Publisher", target.Publisher);
        }

        [TestMethod]
        public void MissingUninstallerAdoptsKindAndCommandsTogether()
        {
            var target = new ApplicationUninstallerEntry();
            var source = new ApplicationUninstallerEntry
            {
                UninstallerKind = UninstallerType.Nsis,
                UninstallString = @"C:\Other\uninstall.exe",
                QuietUninstallString = @"C:\Other\uninstall.exe /S"
            };

            ApplicationEntryMerger.CopyMissingInformation(target, source);

            Assert.AreEqual(source.UninstallerKind, target.UninstallerKind);
            Assert.AreEqual(source.UninstallString, target.UninstallString);
            Assert.AreEqual(source.QuietUninstallString, target.QuietUninstallString);
            Assert.AreEqual(source.UninstallerFullFilename, target.UninstallerFullFilename);
            Assert.AreEqual(source.UninstallerLocation, target.UninstallerLocation);
        }
    }
}
