using System;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using BulkCrapUninstaller.Forms;
using BulkCrapUninstaller.Properties;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BulkCrapUninstallerTests;

[STATestClass]
[TestCategory("RefactorRegression")]
[TestCategory("BCU-97")]
public sealed class LanguageRestartTests
{
    [TestMethod]
    [DataRow("", "fr", "", false)]
    [DataRow("fr", "", "fr", false)]
    [DataRow("fr", "el", "en-US", true)]
    [DataRow("", "fr", "fr", true)]
    [DataRow("fr-CA", "", "fr", true)]
    public void RestartDependsOnTheFinalPreference(string original, string intermediate, string final, bool restart)
    {
        var settings = new Settings { Language = original };
        using var window = new SettingsWindow(settings);
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        typeof(SettingsWindow).GetMethod("OnLoad", flags)!.Invoke(window, new object[] { EventArgs.Empty });
        var language = (ComboBox)window.Controls.Find("comboBoxLanguage", true).Single();
        Assert.AreEqual(original, settings.Language);

        void Commit(string name)
        {
            SettingsChoices.SelectLanguage(language, name);
            typeof(ComboBox).GetMethod("OnSelectionChangeCommitted", flags)!.Invoke(language, [EventArgs.Empty]);
            Assert.AreEqual(name, settings.Language);
        }

        Commit(intermediate);
        settings.SettingBinder.SendUpdates(window);
        Commit(final);
        typeof(SettingsWindow).GetMethod("button2_Click", flags)!.Invoke(window, [window, EventArgs.Empty]);
        Assert.AreEqual(restart, (bool)typeof(SettingsWindow).GetField("_restartRequested", flags)!.GetValue(window)!);
    }
}
