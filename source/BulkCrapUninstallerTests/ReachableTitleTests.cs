using System.Drawing;
using System.Windows.Forms;
using BulkCrapUninstaller.Functions.Tools;
using BulkCrapUninstaller.Properties;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BulkCrapUninstallerTests;

[STATestClass]
[TestCategory("ReauditRegression")]
[TestCategory("BCU-78")]
public sealed class ReachableTitleTests
{
    [TestMethod]
    [DataRow(1919, 1079, false)]
    [DataRow(1919, 30, false)]
    [DataRow(30, 1079, false)]
    [DataRow(50, -80, false)]
    [DataRow(-799, 60, false)]
    [DataRow(-710, 60, false)]
    [DataRow(60, 70, true)]
    [DataRow(0, 0, true)]
    [DataRow(-80, 20, true)]
    [DataRow(1550, 40, true)]
    public void OnlyRestoreAPositionWithAReachableTitleBar(int x, int y, bool reachable) =>
        CheckPosition(new Point(x, y), reachable, [new Rectangle(0, 0, 1920, 1080)]);

    [TestMethod]
    [DataRow(-1500, 80, true)]
    [DataRow(-300, 200, true)]
    [DataRow(-1400, 0, false)]
    [DataRow(-100, 0, true)]
    [DataRow(-1650, 899, false)]
    public void AVisibleTitleOnEitherMonitorIsEnough(int x, int y, bool reachable) =>
        CheckPosition(new Point(x, y), reachable, [new Rectangle(-1600, 50, 1600, 850), new Rectangle(0, 0, 1920, 1080)]);

    private static void CheckPosition(Point position, bool reachable, Rectangle[] areas)
    {
        using var form = new Form { StartPosition = FormStartPosition.CenterScreen };
        var initial = form.Location;
        var settings = new Settings
        {
            MiscFirstRun = false, WindowSize = new Size(800, 560), WindowPosition = position,
            WindowState = FormWindowState.Normal
        };
        SettingTools.RestoreWindow(form, settings, areas);
        Assert.AreEqual(settings.WindowSize, form.Size);
        Assert.AreEqual(reachable ? FormStartPosition.Manual : FormStartPosition.CenterScreen, form.StartPosition);
        Assert.AreEqual(reachable ? position : initial, form.Location);
    }
}
