using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SteamHelper;

namespace BulkCrapUninstallerTests
{
    [TestClass]
    [SuppressMessage("Design", "CA1515:Consider making public types internal", Justification = "MSTest discovers public test classes.")]
    public class SteamManifestTests
    {
        private static readonly string[] ValidManifest = { "\"name\" \"Example Game\"", "\"installdir\" \"Example\"", "\"SizeOnDisk\" \"1234\"" };
        private static readonly string[] EscapingManifest = { "\"installdir\" \"../outside\"" };

        [TestMethod]
        public void ManifestFileNamesMustContainOneValidPositiveAppId()
        {
            Assert.IsTrue(SteamApplicationInfo.TryGetManifestAppId("appmanifest_123.acf", out var id));
            Assert.AreEqual(123, id);
            Assert.IsTrue(SteamApplicationInfo.TryGetManifestAppId("APPMANIFEST_123.ACF", out _));
            foreach (var name in new[] { "appmanifest_.acf", "appmanifest_0.acf", "appmanifest_-1.acf",
                         "appmanifest_2147483648.acf", "prefix_appmanifest_123.acf", "appmanifest_123.acf.bak" })
            {
                Assert.IsFalse(SteamApplicationInfo.TryGetManifestAppId(name, out _), name);
                Assert.IsNull(SteamApplicationInfo.FromAppManifest(new FileInfo(name), new DirectoryInfo(".")));
            }
        }

        [TestMethod]
        public void ManifestValuesRequireTheActualKeyAndHandleEmptyAndEscapedValues()
        {
            var lines = new[] { "\"description\" \"name\"", "\"name\" \"A \\\"quoted\\\" game\"",
                "\"SizeOnDisk\" \"\"", "\"installdir\" \"a\\\\b\"", "\"broken\" \"unterminated" };
            Assert.AreEqual("A \"quoted\" game", SteamApplicationInfo.GetManifestValue(lines, "name"));
            Assert.AreEqual(string.Empty, SteamApplicationInfo.GetManifestValue(lines, "sizeondisk"));
            Assert.AreEqual(@"a\b", SteamApplicationInfo.GetManifestValue(lines, "installdir"));
            Assert.IsNull(SteamApplicationInfo.GetManifestValue(lines, "missing"));
            Assert.IsNull(SteamApplicationInfo.GetManifestValue(lines, "broken"));
        }

        [TestMethod]
        public void ManifestDiscoveryFindsOnlyContainedInstallPaths()
        {
            var root = Directory.CreateTempSubdirectory("bcu-steam-manifest-");
            try
            {
                var apps = Directory.CreateDirectory(Path.Combine(root.FullName, "steamapps"));
                var install = Directory.CreateDirectory(Path.Combine(apps.FullName, "common", "Example"));
                var download = Directory.CreateDirectory(Path.Combine(apps.FullName, "downloading", "123"));
                var workshop = Directory.CreateDirectory(Path.Combine(apps.FullName, "workshop", "content", "123"));
                var workshopManifest = Path.Combine(apps.FullName, "workshop", "appworkshop_123.acf");
                File.WriteAllText(workshopManifest, string.Empty);
                var manifest = new FileInfo(Path.Combine(apps.FullName, "appmanifest_123.acf"));
                File.WriteAllLines(manifest.FullName, ValidManifest);
                var info = SteamApplicationInfo.FromParams(123, manifest, apps, @"C:\Steam\steam.exe");
                Assert.AreEqual("Example Game", info.Name);
                Assert.AreEqual("1234", info.SizeOnDisk);
                Assert.AreEqual(install.FullName, info.InstallDirectory);
                Assert.AreEqual(download.FullName, info.DownloadDirectory);
                Assert.AreEqual(workshop.FullName, info.WorkshopDirectory);
                Assert.AreEqual(workshopManifest, info.WorkshopManifestPath);
                Assert.AreEqual("\"C:\\Steam\\steam.exe\" steam://uninstall/123", info.UninstallString);

                File.WriteAllLines(manifest.FullName, EscapingManifest);
                var escaping = SteamApplicationInfo.FromParams(123, manifest, apps, @"C:\Steam\steam.exe");
                Assert.IsNull(escaping.InstallDirectory);
                Assert.IsNull(escaping.Name);

                var missing = SteamApplicationInfo.FromParams(456, manifest, apps, @"C:\Steam\steam.exe");
                Assert.IsNull(missing.DownloadDirectory);
                Assert.IsNull(missing.WorkshopDirectory);
                Assert.IsNull(missing.WorkshopManifestPath);
            }
            finally { root.Delete(true); }
        }

        [TestMethod]
        public void StreamingManifestParsingPreservesFirstValuesAndUnescapesStrings()
        {
            var root = Directory.CreateTempSubdirectory("bcu-steam-values-");
            try
            {
                var manifest = new FileInfo(Path.Combine(root.FullName, "appmanifest_123.acf"));
                File.WriteAllLines(manifest.FullName, new[]
                {
                    "// \"name\" \"ignored\"",
                    "\"description\" \"name\"",
                    "\"name\" \"unterminated",
                    "\"NAME\" \"A \\\"quoted\\\" game\" // comment",
                    "\"name\" \"later name\"",
                    "\"SizeOnDisk\" \"\"",
                    "\"SizeOnDisk\" \"999\"",
                    "\"installdir\" \"Example\""
                });
                var info = SteamApplicationInfo.FromParams(123, manifest, root, @"C:\Steam\steam.exe");
                Assert.AreEqual("A \"quoted\" game", info.Name);
                Assert.AreEqual(string.Empty, info.SizeOnDisk);
                Assert.IsNull(info.InstallDirectory);
            }
            finally { root.Delete(true); }
        }
    }
}
