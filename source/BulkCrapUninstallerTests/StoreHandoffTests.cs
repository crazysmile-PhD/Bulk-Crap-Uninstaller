using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BulkCrapUninstallerTests
{
    [TestClass]
    public sealed class StoreHandoffTests
    {
        [TestMethod]
        public void SteamHandsOffTheSelectedGameAndDoesNotReportCompletion()
        {
            System.Diagnostics.ProcessStartInfo? request = null;
            var result = SteamHelper.SteamUninstaller.Handoff(123, @"C:\Steam\Steam.exe", value => request = value);
            Assert.IsNotNull(request);
            Assert.AreEqual(@"C:\Steam\Steam.exe", request.FileName);
            CollectionAssert.AreEqual((string[])["steam://uninstall/123"], request.ArgumentList.ToArray());
            Assert.AreEqual(0x40002001, result);
            Assert.Throws<NotSupportedException>(() => SteamHelper.SteamUninstaller.UninstallSteamApp(123, true));
            Assert.Throws<IOException>(() => SteamHelper.SteamUninstaller.Handoff(123, "steam.exe", _ => throw new IOException()));
        }

        [TestMethod]
        public void StoreManifestNamesAndOculusExecutableCannotEscapeGameDirectory()
        {
            foreach (var name in new[] { "..", ".", @"..\outside", @"C:\outside", @"sub\directory", "name.", " name" })
            {
                Assert.IsFalse(SteamHelper.SteamApplicationInfo.IsSingleDirectoryName(name), name);
                Assert.IsFalse(OculusHelper.OculusManager.IsSingleDirectoryName(name), name);
            }
            var root = Path.Combine(Path.GetTempPath(), "oculus-app");
            Assert.IsNull(OculusHelper.OculusManager.ResolveContainedLaunchPath(root, @"..\outside.exe"));
            Assert.AreEqual(Path.Combine(root, "bin", "game.exe"), OculusHelper.OculusManager.ResolveContainedLaunchPath(root, @"bin\game.exe"));
        }

        [TestMethod]
        public void OculusHandoffOpensOfficialClientWithoutChangingFiles()
        {
            var root = Directory.CreateTempSubdirectory("bcu-oculus-test-");
            try
            {
                var library = Path.Combine(root.FullName, "library");
                var game = Directory.CreateDirectory(Path.Combine(library, "Software", "game-name"));
                var sentinel = Path.Combine(game.FullName, "keep.txt");
                File.WriteAllText(sentinel, "keep");
                var client = Path.Combine(root.FullName, "OculusClient.exe");
                File.WriteAllText(client, "fake");
                System.Diagnostics.ProcessStartInfo? request = null;
                string? message = null;
                var result = OculusHelper.Program.OpenClientForUninstall("game-name", library, client, value => request = value,
                    value => message = value, "Displayed Game");
                Assert.AreEqual(0x40002001, result);
                Assert.IsNotNull(request);
                Assert.IsNotNull(message);
                Assert.AreEqual(client, request.FileName);
                StringAssert.Contains(message, "Displayed Game", StringComparison.Ordinal);
                StringAssert.Contains(message, game.FullName, StringComparison.Ordinal);
                Assert.AreEqual("keep", File.ReadAllText(sentinel));
            }
            finally { root.Delete(true); }
        }
    }
}
