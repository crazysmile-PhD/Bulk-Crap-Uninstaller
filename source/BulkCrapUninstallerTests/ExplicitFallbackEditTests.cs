using System.Drawing;
using System.IO;
using System.Windows.Forms;
using BulkCrapUninstaller.Forms;
using BulkCrapUninstaller.Functions.Tools;
using BulkCrapUninstaller.Properties;
using Klocman.Binding.Settings;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BulkCrapUninstallerTests;

[STATestClass]
[DoNotParallelize]
[TestCategory("RefactorRegression")]
[TestCategory("BCU-95")]
public sealed class ExplicitFallbackEditTests
{
    [TestMethod]
    [DataRow(0, 0)]
    [DataRow(99, 88)]
    [DataRow(125, 85)]
    public void ExplicitPositionWinsOnceAndAnUntouchedWindowPreservesTheRecoveredFile(int x, int y)
    {
        using var window = new MainWindow { StartPosition = FormStartPosition.Manual, Location = new Point(125, 85) };
        var oldPath = PortableSettingsProvider.AppSettingsPathOverride;
        var oldName = PortableSettingsProvider.ApplicationNameOverride;
        var directory = Directory.CreateTempSubdirectory("bcu-origin-");
        try
        {
            PortableSettingsProvider.AppSettingsPathOverride = directory.FullName;
            PortableSettingsProvider.ApplicationNameOverride = "Fixture";
            var saved = new Settings
            {
                Language = "fr", MiscFirstRun = false, WindowPosition = new Point(41, 53),
                WindowSize = new Size(1277, 845), WindowState = FormWindowState.Maximized
            };
            saved.Save();
            var settings = new Settings();
            var manager = new SettingTools(settings.SettingBinder, window);
            using (File.Open(Path.Combine(directory.FullName, "Fixture.settings"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                manager.LoadSettings();
                Assert.IsTrue(settings.MiscFirstRun);
            }
            var initial = window.Location;
            window.Location = new Point(x, y);
            manager.SaveSettings();
            var after = new Settings();
            Assert.AreEqual(window.Location == initial ? saved.WindowPosition : window.Location, after.WindowPosition);
            Assert.AreEqual(saved.WindowSize, after.WindowSize);
            Assert.AreEqual(saved.WindowState, after.WindowState);
            Assert.AreEqual(saved.Language, after.Language);

            after.WindowPosition = new Point(66, 77);
            after.Save();
            manager.SaveSettings();
            Assert.AreEqual(after.WindowPosition, new Settings().WindowPosition);
        }
        finally
        {
            PortableSettingsProvider.AppSettingsPathOverride = oldPath;
            PortableSettingsProvider.ApplicationNameOverride = oldName;
            directory.Delete(true);
        }
    }
}
