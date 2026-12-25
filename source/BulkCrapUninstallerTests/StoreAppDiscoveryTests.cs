using System;
using System.IO;
using Klocman;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Uninstaller;
using Windows.ApplicationModel;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using StoreAppHelper;

namespace BulkCrapUninstallerTests
{
    [TestClass]
    public sealed class StoreAppDiscoveryTests
    {
        private const string Identity = "Example.Widget_1.2.3.4_x64__8wekyb3d8bbwe";

        [TestMethod]
        public void MissingMetadataDoesNotHidePackages()
        {
            Assert.AreEqual("Fallback", AppManager.DisplayNameOrDefault("MS-RESOURCE:AppName", "Fallback"));
            Assert.AreEqual("Fallback", AppManager.DisplayNameOrDefault(null, "Fallback"));
            Assert.AreEqual("Widget", AppManager.DisplayNameOrDefault("Widget", "Fallback"));
        }

        [TestMethod]
        [DataRow("Widget")]
        [DataRow("Widget_1.0_x64__8wekyb3d8bbwe")]
        [DataRow("Widget_1.0.3.65536_x64__8wekyb3d8bbwe")]
        [DataRow("Widget_1.0.3.4_x64__8wekyb3d8bbwe_extra")]
        [DataRow("Widget_1.0.3.4_x64__8wekyb3d8bbwe\"")]
        [DataRow("Widget_1.0.3.4_x64__8wekyb3d8bbwe\r\n")]
        [DataRow("Widget_1.0.3.4_x64_..\\System_8wekyb3d8bbwe")]
        [DataRow("Widget_1.0.3.4_x64__")]
        public void RejectMalformedPackageIdentity(string value)
        {
            Assert.IsFalse(StorePackage.IsFullName(value));
            Assert.Throws<ArgumentException>(() => AppManager.UninstallApp(value));
        }

        [TestMethod]
        public void DeploymentRequiresTheExactInstalledMainPackage()
        {
            const PackageSignatureKind store = PackageSignatureKind.Store;
            Assert.IsTrue(AppManager.CanRemove(Identity, Identity, store, false, false, false, false));
            Assert.IsFalse(AppManager.CanRemove(Identity, Identity.Replace("1.2", "1.3", StringComparison.Ordinal), store, false, false, false, false));
            Assert.IsFalse(AppManager.CanRemove(Identity, Identity, PackageSignatureKind.System, false, false, false, false));
            Assert.IsFalse(AppManager.CanRemove(Identity, Identity, store, true, false, false, false));
            Assert.IsFalse(AppManager.CanRemove(Identity, Identity, store, false, true, false, false));
            Assert.IsFalse(AppManager.CanRemove(Identity, Identity, store, false, false, true, false));
            Assert.IsFalse(AppManager.CanRemove(Identity, Identity, store, false, false, false, true));
        }

        [TestMethod]
        public void StoreUsesTheSelectedIdentityAndNeverExecutesDisplayStrings()
        {
            var root = Directory.CreateTempSubdirectory("bcu-package-");
            try
            {
                var helper = Path.Combine(root.FullName, "StoreAppHelper.exe");
                File.WriteAllText(helper, "test");
                var entry = new ApplicationUninstallerEntry
                {
                    UninstallerKind = UninstallerType.StoreApp, CacheIdOverride = Identity,
                    Comment = "wrong", UninstallString = "cmd.exe /c wrong", QuietUninstallString = "cmd.exe /c wrong"
                };
                var info = UninstallManager.CreateStartInfo(entry, true, root.FullName);
                Assert.AreEqual(helper, info.FileName);
                Assert.HasCount(2, info.ArgumentList);
                Assert.AreEqual("/uninstall", info.ArgumentList[0]);
                Assert.AreEqual(Identity, info.ArgumentList[1]);
                Assert.AreEqual(StoreAppFactory.GetPowerShellRemoveCommand(Identity),
                    Assert.ContainsSingle(StoreAppFactory.ToPowerShellRemoveCommands([entry])));
                entry.IsProtected = true;
                Assert.Throws<IOException>(() => UninstallManager.CreateStartInfo(entry, false, root.FullName));
                Assert.IsEmpty(StoreAppFactory.ToPowerShellRemoveCommands([entry]));
                entry.IsProtected = false;
                entry.CacheIdOverride = "bad";
                Assert.Throws<IOException>(() => UninstallManager.CreateStartInfo(entry, false, root.FullName));
            }
            finally { root.Delete(true); }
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
                Assert.AreEqual(logo, AppManager.ResolveLogo(root.FullName, new Uri(logo)));
                Assert.AreEqual(logo, AppManager.ResolveLogo(root.FullName, new Uri("ms-appx:///Assets/Logo.png")));
                Assert.IsNull(AppManager.ResolveLogo(root.FullName, new Uri("https://example.org/Logo.png")));
                Assert.IsNull(AppManager.ResolveLogo(root.FullName, new Uri("file://server/share/Logo.png")));
                Assert.IsNull(AppManager.ResolveLogo(root.FullName, new Uri("ms-appx:///Assets/Logo.png%3Astream")));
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
