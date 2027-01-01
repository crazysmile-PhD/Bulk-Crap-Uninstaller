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
    [TestCategory("BCU-114")]
    [DataRow("", "fr", "", false, true)]
    [DataRow("fr", "", "fr", false, false)]
    [DataRow("fr", "el", "en-US", true, true)]
    [DataRow("", "fr", "fr", true, true)]
    [DataRow("", "fr", "fr", true, false)]
    [DataRow("fr-CA", "", "fr", true, false)]
    public void RestartDependsOnTheFinalPreference(string original, string intermediate, string final,
        bool restart, bool closeByButton)
    {
        var settings = new Settings { Language = original };
        using var window = new SettingsWindow(settings) { Opacity = 0, ShowInTaskbar = false };
        var language = (ComboBox)window.Controls.Find("comboBoxLanguage", true).Single();
        string? initial = null;
        string? changed = null;
        window.Shown += (_, _) =>
        {
            initial = settings.Language;
            Commit(intermediate);
            changed = settings.Language;
            settings.SettingBinder.SendUpdates(window);
            Commit(final);
            if (closeByButton) window.CancelButton!.PerformClick();
            else window.Close();
        };
        window.ShowDialog();
        Assert.AreEqual(original, initial);
        Assert.AreEqual(intermediate, changed);
        Assert.AreEqual(final, settings.Language);
        Assert.AreEqual(restart, window.LanguageChanged);

        void Commit(string name)
        {
            SettingsChoices.SelectLanguage(language, name);
            typeof(ComboBox).GetMethod("OnSelectionChangeCommitted", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(language, [EventArgs.Empty]);
        }
    }
}
