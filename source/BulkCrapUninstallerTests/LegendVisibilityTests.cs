#nullable enable
using System;
using BulkCrapUninstaller.Forms;
using BulkCrapUninstaller.Properties;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BulkCrapUninstallerTests;

[TestClass]
[TestCategory("P3Regression")]
[TestCategory("BCU-51")]
public sealed class LegendVisibilityTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void EarlyCancellationCannotReplayAnUncapturedPreference(bool previous)
    {
        var settings = new Settings { UninstallerListShowLegend = previous };
        var state = new MainWindow.LegendVisibility();
        state.SetVisible(true, settings, _ => { }, _ => Assert.Fail());
        Assert.AreEqual(previous, settings.UninstallerListShowLegend);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ATemporaryHideKeepsThePreferenceAndDoesNotAffectALaterCancellation(bool previous)
    {
        var settings = new Settings { UninstallerListShowLegend = previous };
        var state = new MainWindow.LegendVisibility();
        var main = true;
        var legend = previous;
        void Set(bool visible) => state.SetVisible(visible, settings, value => main = value, value =>
        {
            legend = value;
            if (!value) state.LegendHidden(settings);
        });
        Set(false);
        Assert.IsFalse(main);
        Assert.IsFalse(legend);
        Assert.AreEqual(previous, settings.UninstallerListShowLegend);
        Set(true);
        Assert.IsTrue(main);
        Assert.AreEqual(previous, legend);
        settings.UninstallerListShowLegend = !previous;
        Set(true);
        Assert.AreEqual(!previous, settings.UninstallerListShowLegend);
        state.LegendHidden(settings);
        Assert.IsFalse(settings.UninstallerListShowLegend);
    }

    [TestMethod]
    public void RepeatedCallsAndAnUpdatedPreferenceAreSafeWhileTheWindowIsHidden()
    {
        var settings = new Settings { UninstallerListShowLegend = true };
        var state = new MainWindow.LegendVisibility();
        state.SetVisible(false, settings, _ => { }, _ => state.LegendHidden(settings));
        state.SetVisible(false, settings, _ => Assert.Fail(), _ => Assert.Fail());
        settings.UninstallerListShowLegend = false;
        state.SetVisible(true, settings, visible => Assert.IsTrue(visible), visible => Assert.IsFalse(visible));
        Assert.IsFalse(settings.UninstallerListShowLegend);
    }
}
