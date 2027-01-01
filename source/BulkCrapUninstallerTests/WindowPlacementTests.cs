#nullable enable
using System;
using System.Drawing;
using System.Windows.Forms;
using BulkCrapUninstaller.Functions.Tools;
using BulkCrapUninstaller.Properties;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BulkCrapUninstallerTests;

[STATestClass]
[TestCategory("P3Regression")]
[TestCategory("BCU-49")]
public sealed class WindowPlacementTests
{
    [TestMethod]
    [DataRow(0, 0, true)]
    [DataRow(1, 1, true)]
    [DataRow(-1400, 64, true)]
    [DataRow(4000, 3000, false)]
    [DataRow(-3000, -1200, false)]
    public void SizeIsRestoredEvenWhenTheSavedMonitorIsGone(int x, int y, bool onScreen)
    {
        using var form = new Form { StartPosition = FormStartPosition.CenterScreen, MinimumSize = new Size(300, 200) };
        var initial = form.Location;
        var settings = new Settings
        {
            MiscFirstRun = false, WindowSize = new Size(780, 430), WindowPosition = new Point(x, y),
            WindowState = FormWindowState.Minimized
        };
        SettingTools.RestoreWindow(form, settings, [new Rectangle(0, 0, 1920, 1080), new Rectangle(-1600, 0, 1600, 900)]);
        Assert.AreEqual(settings.WindowSize, form.Size);
        Assert.AreEqual(onScreen ? settings.WindowPosition : initial, form.Location);
        Assert.AreEqual(onScreen ? FormStartPosition.Manual : FormStartPosition.CenterScreen, form.StartPosition);
        Assert.AreEqual(FormWindowState.Normal, form.WindowState);
    }

    [TestMethod]
    [DataRow(false, 800, true)]
    [DataRow(true, 800, false)]
    [DataRow(false, 0, false)]
    [DataRow(false, 150, false)]
    public void FirstLaunchAndInvalidSizesKeepTheDefaultLayout(bool first, int width, bool restore)
    {
        using var form = new Form { StartPosition = FormStartPosition.CenterScreen, MinimumSize = new Size(300, 200) };
        var settings = new Settings
        {
            MiscFirstRun = first, WindowPosition = Point.Empty, WindowSize = new Size(width, 600),
            WindowState = FormWindowState.Maximized
        };
        var previous = form.Size;
        SettingTools.RestoreWindow(form, settings, [new Rectangle(0, 0, 1920, 1080)]);
        Assert.AreEqual(restore ? settings.WindowSize : previous, form.Size);
        Assert.AreEqual(restore ? FormWindowState.Maximized : FormWindowState.Normal, form.WindowState);
    }
}
