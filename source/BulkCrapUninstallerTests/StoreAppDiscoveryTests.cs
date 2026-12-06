using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Xml;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using StoreAppHelper;

namespace BulkCrapUninstallerTests
{
    [TestClass]
    [SuppressMessage("Design", "CA1515:Consider making public types internal", Justification = "MSTest discovers public test classes.")]
    public class StoreAppDiscoveryTests
    {
        [TestMethod]
        public void ManifestPropertiesAreOptionalAndNamespaced()
        {
            const string manifest = "<Package xmlns=\"urn:test\"><Properties><DisplayName>My app</DisplayName><PublisherDisplayName>Publisher</PublisherDisplayName></Properties></Package>";
            var properties = AppManager.ReadManifestProperties(manifest);
            Assert.AreEqual("My app", properties.DisplayName);
            Assert.AreEqual("Publisher", properties.PublisherDisplayName);
            Assert.IsNull(properties.Logo);

            properties = AppManager.ReadManifestProperties("<Package xmlns=\"urn:test\" />");
            Assert.IsNull(properties.DisplayName);
            Assert.IsNull(properties.Logo);
            Assert.AreEqual("Fallback", AppManager.FirstValidName(null, "MS-RESOURCE:AppName", " ", "Fallback"));
            Assert.Throws<XmlException>(() => AppManager.ReadManifestProperties("<!DOCTYPE Package [<!ENTITY x SYSTEM 'file:///test'>]><Package>&x;</Package>"));
        }

        [TestMethod]
        public void LogoLookupFindsLegitimatePathsAndRejectsEscapes()
        {
            var root = Directory.CreateTempSubdirectory("bcu-store-icons-");
            try
            {
                var assets = Directory.CreateDirectory(Path.Combine(root.FullName, "Assets"));
                var logo = Path.Combine(assets.FullName, "Logo.png");
                File.WriteAllText(logo, "");
                Assert.AreEqual(logo, AppManager.ExtractDisplayIcon(root.FullName, @"Assets\Logo.png"));
                Assert.AreEqual(logo, AppManager.ExtractDisplayIcon(root.FullName, "Assets/Logo.png"));
                Assert.AreEqual(logo, AppManager.ExtractDisplayIcon(root.FullName, @"Assets\..\Assets\Logo.png"));
                Assert.IsNull(AppManager.ExtractDisplayIcon(root.FullName, null));
                Assert.IsNull(AppManager.ExtractDisplayIcon(root.FullName, @"..\outside.png"));
                Assert.IsNull(AppManager.ExtractDisplayIcon(root.FullName, logo));
                Assert.IsNull(AppManager.ExtractDisplayIcon(root.FullName, @"C:relative.png"));
                Assert.IsNull(AppManager.ExtractDisplayIcon(root.FullName, @"\\server\share\logo.png"));
                Assert.IsNull(AppManager.ExtractDisplayIcon(root.FullName, @"Assets\missing.png"));

                File.Delete(logo);
                var scaled = Path.Combine(assets.FullName, "Logo.scale-100.png");
                File.WriteAllText(scaled, "");
                Assert.AreEqual(scaled, AppManager.ExtractDisplayIcon(root.FullName, @"Assets\Logo.png"));
                File.Delete(scaled);
                var localizedAssets = Directory.CreateDirectory(Path.Combine(root.FullName, "en-us", "Assets"));
                var localized = Path.Combine(localizedAssets.FullName, "Logo.scale-100.png");
                File.WriteAllText(localized, "");
                Assert.AreEqual(localized, AppManager.ExtractDisplayIcon(root.FullName, @"Assets\Logo.png"));
            }
            finally { root.Delete(true); }
        }
    }
}
