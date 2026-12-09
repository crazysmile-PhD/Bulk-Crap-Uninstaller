using System;
using System.IO;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SteamHelper;

namespace BulkCrapUninstallerTests
{
    [TestClass]
    [SuppressMessage("Design", "CA1515:Consider making public types internal", Justification = "MSTest discovers public test classes.")]
    public class SteamInstallationTests
    {
        [TestMethod]
        public void FindsSteamExecutableInCommandsWithDottedPunctuatedDirectories()
        {
            var root = Directory.CreateTempSubdirectory("bcu-steam-command-");
            try
            {
                var directory = Directory.CreateDirectory(Path.Combine(root.FullName, "Steam.Library-SSD"));
                var executable = Path.Combine(directory.FullName, "steam.exe");
                File.WriteAllText(executable, string.Empty);

                Assert.AreEqual(executable, SteamInstallation.GetExecutableFromCommand(executable + " \"%1\""));
                Assert.AreEqual(executable, SteamInstallation.GetExecutableFromCommand(executable));
                Assert.AreEqual(executable, SteamInstallation.GetExecutableFromCommand(executable + @",-config=C:\other\settings.cfg"));
                Assert.AreEqual(executable, SteamInstallation.GetExecutableFromCommand("\"" + executable + "\" -arg"));

                var misleadingDirectory = Directory.CreateDirectory(Path.Combine(root.FullName, "Steam.exe-cache"));
                var nestedExecutable = Path.Combine(misleadingDirectory.FullName, "steam.exe");
                File.WriteAllText(Path.Combine(root.FullName, "Steam.exe"), string.Empty);
                File.WriteAllText(nestedExecutable, string.Empty);
                Assert.AreEqual(nestedExecutable, SteamInstallation.GetExecutableFromCommand(nestedExecutable + " -arg"));

                var ambiguousDirectory = Directory.CreateDirectory(Path.Combine(root.FullName, "Steam.Library-SSD=fast;1"));
                var ambiguousExecutable = Path.Combine(ambiguousDirectory.FullName, "steam.exe");
                File.WriteAllText(ambiguousExecutable, string.Empty);
                Assert.AreEqual(ambiguousExecutable, SteamInstallation.GetExecutableFromCommand(ambiguousExecutable + " -arg"));
            }
            finally { root.Delete(true); }
        }

        [TestMethod]
        public void DiscoversModernAndLegacyLibrariesWithoutDuplicateOrRelativePaths()
        {
            var root = Directory.CreateTempSubdirectory("bcu-steam-libraries-");
            try
            {
                var install = Directory.CreateDirectory(Path.Combine(root.FullName, "install"));
                var primary = Directory.CreateDirectory(Path.Combine(install.FullName, "SteamApps"));
                var modern = Directory.CreateDirectory(Path.Combine(root.FullName, "modern", "steamapps"));
                var legacy = Directory.CreateDirectory(Path.Combine(root.FullName, "legacy", "steamapps"));
                var config = Directory.CreateDirectory(Path.Combine(install.FullName, "config"));
                static string Escape(string path) => path.Replace(@"\", @"\\", StringComparison.Ordinal);
                File.WriteAllText(Path.Combine(config.FullName, "libraryfolders.vdf"),
                    "\"path\" \"" + Escape(modern.Parent!.FullName) + "\" // \"modern library\"\n" +
                    "\"1\" \"" + Escape(legacy.Parent!.FullName) + "\"\n" +
                    "\"42\" \"12345\"\n");
                File.WriteAllText(Path.Combine(primary.FullName, "libraryfolders.vdf"),
                    "\"PATH\" \"" + Escape(modern.Parent.FullName.ToUpperInvariant()) + "\"\n" +
                    "// \"path\" \"" + Escape(root.FullName) + "\"\n" +
                    "\"path\" \"unterminated\n");

                var actual = SteamInstallation.FindSteamAppsLocations(install.FullName).ToArray();
                Assert.AreEqual(3, actual.Length);
                Assert.IsTrue(actual.Contains(primary.FullName, StringComparer.OrdinalIgnoreCase));
                Assert.IsTrue(actual.Contains(modern.FullName, StringComparer.OrdinalIgnoreCase));
                Assert.IsTrue(actual.Contains(legacy.FullName, StringComparer.OrdinalIgnoreCase));
            }
            finally { root.Delete(true); }
        }

        [TestMethod]
        public void SteamHandoffRejectsInvalidIdentityBeforeLaunching()
        {
            var launched = false;
            Assert.Throws<ArgumentOutOfRangeException>(() => SteamUninstaller.Handoff(0, "steam.exe", _ => launched = true));
            Assert.Throws<ArgumentException>(() => SteamUninstaller.Handoff(42, " ", _ => launched = true));
            Assert.Throws<ArgumentNullException>(() => SteamUninstaller.Handoff(42, "steam.exe", null!));
            Assert.IsFalse(launched);
        }
    }
}
