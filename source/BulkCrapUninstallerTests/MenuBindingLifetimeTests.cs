using System.Windows.Forms;
using BulkCrapUninstaller.Forms;
using BulkCrapUninstaller.Properties;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BulkCrapUninstallerTests;

[STATestClass]
[TestCategory("ReauditRegression")]
[TestCategory("BCU-64")]
public sealed class MenuBindingLifetimeTests
{
    [TestMethod]
    [DataRow(true, false)]
    [DataRow(false, false)]
    [DataRow(true, true)]
    [DataRow(false, true)]
    public void EachClickUsesOnlyTheCurrentSubscription(bool toggle, bool native)
    {
        var settings = new Settings { ShowTreeMap = false };
        var binder = settings.SettingBinder;
        using var menu = new ToolStripMenuItem { CheckOnClick = native };
        var writes = 0;
        settings.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(Settings.ShowTreeMap)) writes++; };
        for (var cycle = 0; cycle < 4; cycle++)
        {
            var tag = new object();
            binder.BindControl(menu, s => s.ShowTreeMap, tag, toggle);
            binder.SendUpdates(tag);
            var before = settings.ShowTreeMap;
            writes = 0;
            menu.PerformClick();
            Assert.AreEqual((native || toggle) ? 1 : 0, writes);
            Assert.AreEqual((native || toggle) ? !before : before, settings.ShowTreeMap);
            Assert.AreEqual(settings.ShowTreeMap, menu.Checked);

            menu.Checked = !menu.Checked;
            Assert.AreEqual(menu.Checked, settings.ShowTreeMap);
            binder.RemoveHandlers(tag);
            var previous = menu.Checked;
            writes = 0;
            menu.PerformClick();
            Assert.AreEqual(0, writes);
            Assert.AreEqual(native ? !previous : previous, menu.Checked);
            Assert.AreEqual(previous, settings.ShowTreeMap);
        }
    }

    [TestMethod]
    public void DisposedWindowDoesNotReceiveGlobalMenuUpdates()
    {
        var binder = Settings.Default.SettingBinder;
        var original = Settings.Default.ShowTreeMap;
        using var window = new MainWindow();
        var calls = 0;
        binder.Subscribe((_, _) => calls++, s => s.ShowTreeMap, window);
        try
        {
            window.Dispose();
            Settings.Default.ShowTreeMap = !original;
            Assert.AreEqual(0, calls);
        }
        finally
        {
            binder.RemoveHandlers(window);
            Settings.Default.ShowTreeMap = original;
        }
    }

    [TestMethod]
    public void RemovalDuringClickDoesNotToggleAnAlreadyReboundMenuItem()
    {
        var settings = new Settings { ShowTreeMap = false };
        var binder = settings.SettingBinder;
        using var menu = new ToolStripMenuItem();
        var old = new object();
        menu.Click += (_, _) =>
        {
            binder.RemoveHandlers(old);
            binder.BindControl(menu, s => s.ShowTreeMap, this, clickingChangesChecked: false);
        };
        binder.BindControl(menu, s => s.ShowTreeMap, old);
        menu.PerformClick();
        Assert.IsFalse(menu.Checked);
        Assert.IsFalse(settings.ShowTreeMap);
        binder.RemoveHandlers(this);
    }
}
