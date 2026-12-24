using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OculusHelper;

namespace BulkCrapUninstallerTests
{
    [TestClass]
    public sealed class OculusManifestTests
    {
        [TestMethod]
        public void ReadsValidManifestFieldsAndKeepsLaunchPathInsideInstallDirectory()
        {
            var root = Directory.CreateTempSubdirectory("bcu-oculus-manifest-");
            try
            {
                var manifestDir = Directory.CreateDirectory(Path.Combine(root.FullName, "Manifests"));
                var appDir = Directory.CreateDirectory(Path.Combine(root.FullName, "Software", "game"));
                File.WriteAllText(Path.Combine(manifestDir.FullName, "game.json"),
                    "{ /* comment */ \"canonicalName\":\"game\", \"canonicalName\":\"other\", " +
                    "\"version\":42, \"isCore\":true, \"launchFile\":\"bin/game.exe\", }");

                var app = OculusManager.QueryOculusApps(new[] { root.FullName }).Single();
                Assert.AreEqual("game", app.CanonicalName);
                Assert.AreEqual("42", app.Version);
                Assert.AreEqual(true, app.IsCore);
                Assert.AreEqual(Path.Combine(appDir.FullName, "bin", "game.exe"), app.LaunchFile);
            }
            finally { root.Delete(true); }
        }

        [TestMethod]
        public void SkipsInvalidManifestsAndRejectsEscapingLaunchPaths()
        {
            var root = Directory.CreateTempSubdirectory("bcu-oculus-manifest-");
            try
            {
                var manifestDir = Directory.CreateDirectory(Path.Combine(root.FullName, "Manifests"));
                Directory.CreateDirectory(Path.Combine(root.FullName, "Software", "safe"));
                File.WriteAllText(Path.Combine(manifestDir.FullName, "safe.json"),
                    "{\"canonicalName\":\"safe\",\"version\":null,\"isCore\":\"false\",\"launchFile\":\"../outside.exe\"}");
                File.WriteAllText(Path.Combine(manifestDir.FullName, "bad.json"), "{invalid");
                File.WriteAllText(Path.Combine(manifestDir.FullName, "array.json"), "[]");
                File.WriteAllText(Path.Combine(manifestDir.FullName, "mismatch.json"), "{\"canonicalName\":\"safe\"}");
                File.WriteAllText(Path.Combine(manifestDir.FullName, "nested.json"), "{\"canonicalName\":{\"name\":\"safe\"}}");

                var app = OculusManager.QueryOculusApps(new[] { root.FullName }).Single();
                Assert.AreEqual("safe", app.CanonicalName);
                Assert.AreEqual(string.Empty, app.Version);
                Assert.AreEqual(false, app.IsCore);
                Assert.IsNull(app.LaunchFile);
            }
            finally { root.Delete(true); }
        }
    }
}
