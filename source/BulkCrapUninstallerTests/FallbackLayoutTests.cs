#nullable enable
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using BulkCrapUninstaller.Forms;
using BulkCrapUninstaller.Functions.Tools;
using BulkCrapUninstaller.Properties;
using Klocman.Binding.Settings;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BulkCrapUninstallerTests;

[STATestClass]
[DoNotParallelize]
[TestCategory("ReauditRegression")]
[TestCategory("BCU-05")]
public sealed class FallbackLayoutTests
{
    [TestMethod]
    [DataRow("none")]
    [DataRow("language")]
    [DataRow("hide")]
    [DataRow("width")]
    [DataRow("sort")]
    [DataRow("move")]
    [DataRow("resize")]
    public void ClosingAfterALockedReadPreservesEveryUneditedPreference(string edit)
    {
        using var window = new MainWindow();
        // On small desktops the initial window can already be at the system size limit.
        window.MaximumSize = window.Size;
        var resized = window.Size - new Size(77, 38);
        var directory = Directory.CreateTempSubdirectory("bcu-layout-");
        var oldPath = PortableSettingsProvider.AppSettingsPathOverride;
        var oldName = PortableSettingsProvider.ApplicationNameOverride;
        try
        {
            PortableSettingsProvider.AppSettingsPathOverride = directory.FullName;
            PortableSettingsProvider.ApplicationNameOverride = "Fixture";
            var list = window.uninstallerObjectListView;
            var initial = list.SaveState();
            var columns = list.AllColumns.Skip(1).Where(c => c.IsVisible && c.Hideable && !c.FillsFreeSpace).ToArray();
            var hidden = columns[0];
            var sized = columns[1];
            var edited = columns[2];
            hidden.IsVisible = false;
            sized.Width += 67;
            list.Rows.Primary = sized;
            list.Rows.Direction = SortOrder.Descending;
            list.RebuildColumns();
            var custom = list.SaveState();
            var restoredWidth = sized.Width;
            Assert.AreNotEqual(initial, custom);
            Assert.IsTrue(list.RestoreState(initial));

            var preset = new Settings
            {
                Language = "fr", MiscFirstRun = false, WindowSize = window.Size - new Size(55, 17),
                WindowPosition = new Point(41, 53), UninstallerListViewState = custom
            };
            preset.Save();
            var file = Path.Combine(directory.FullName, "Fixture.settings");
            var before = File.ReadAllBytes(file);
            var settings = new Settings();
            var manager = new SettingTools(settings.SettingBinder, window);
            using (File.Open(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                manager.LoadSettings();
                Assert.IsTrue(settings.MiscFirstRun);
                Assert.IsTrue(hidden.IsVisible);
            }

            if (edit != "none")
            {
                // Normal startup placement and completion of the first refresh.
                window.Location = new Point(162, 121);
                manager.RememberInitialLayout();
                settings.MiscFirstRun = false;
            }

            switch (edit)
            {
                case "language": settings.Language = "de"; break;
                case "hide":
                    edited.IsVisible = false;
                    list.RebuildColumns();
                    break;
                case "width": edited.Width += 65; break;
                case "sort":
                    list.Rows.Primary = edited;
                    list.Rows.Direction = SortOrder.Ascending;
                    break;
                case "move": edited.DisplayIndex = 0; break;
                case "resize": window.Size = resized; break;
            }
            var expectedWidth = edited.Width;
            manager.SaveSettings();
            if (edit == "none") CollectionAssert.AreEqual(before, File.ReadAllBytes(file));
            var reopened = new Settings();
            Assert.AreEqual(edit == "language" ? "de" : "fr", reopened.Language);
            Assert.AreEqual(preset.WindowPosition, reopened.WindowPosition);
            Assert.AreEqual(edit == "resize" ? resized : preset.WindowSize, reopened.WindowSize);
            if (edit is "none" or "language" or "resize") Assert.AreEqual(custom, reopened.UninstallerListViewState);

            settings.Reload();
            manager.LoadSettings();
            Assert.IsFalse(hidden.IsVisible);
            Assert.AreEqual(restoredWidth, sized.Width);
            Assert.AreEqual(edit != "hide", edited.IsVisible);
            if (edit == "width") Assert.AreEqual(expectedWidth, edited.Width);
            if (edit == "move") Assert.AreEqual(0, edited.DisplayIndex);
            Assert.AreSame(edit == "sort" ? edited : sized, list.Rows.Primary);
            Assert.AreEqual(edit == "sort" ? SortOrder.Ascending : SortOrder.Descending, list.Rows.Direction);
            Assert.AreEqual(reopened.WindowSize, window.Size);

            // A successful reload must restore normal automatic saves.
            window.Location = new Point(80, 80);
            hidden.IsVisible = true;
            list.RebuildColumns();
            manager.SaveSettings();
            var next = new Settings();
            Assert.AreEqual(window.Location, next.WindowPosition);
            Assert.AreEqual(list.SaveState(), next.UninstallerListViewState);
        }
        finally
        {
            PortableSettingsProvider.AppSettingsPathOverride = oldPath;
            PortableSettingsProvider.ApplicationNameOverride = oldName;
            directory.Delete(true);
        }
    }
}
