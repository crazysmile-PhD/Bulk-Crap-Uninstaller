#nullable enable
using System;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using BulkCrapUninstaller.Forms;
using BulkCrapUninstaller.Properties;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BulkCrapUninstallerTests;

[STATestClass]
[TestCategory("P3Regression")]
[TestCategory("BCU-48")]
public sealed class LanguagePreferenceTests
{
    [TestMethod]
    [DataRow("fr-CA", "fr")]
    [DataRow("fr", "fr")]
    [DataRow("en-US", "en-US")]
    [DataRow("is-IS", "")]
    [DataRow("", "")]
    public void DisplayFallbackIsNotAUserChoice(string stored, string shown)
    {
        var settings = new Settings { Language = stored };
        using var window = new SettingsWindow(settings) { Opacity = 0, ShowInTaskbar = false };
        window.Show();
        var language = (ComboBox)window.Controls.Find("comboBoxLanguage", true).Single();
        Assert.AreEqual(stored, settings.Language);
        using var expected = new ComboBox();
        SettingsChoices.AddLanguages(expected);
        SettingsChoices.SelectLanguage(expected, shown);
        Assert.AreEqual(expected.SelectedIndex, language.SelectedIndex);
        settings.SettingBinder.SendUpdates(window);
        window.Close();
        Assert.AreEqual(stored, settings.Language);
    }

    [TestMethod]
    [DataRow("el")]
    [DataRow("")]
    public void ACommittedLanguageChoiceUpdatesTheStoredPreference(string chosen)
    {
        var settings = new Settings { Language = "fr" };
        using var window = new SettingsWindow(settings) { Opacity = 0, ShowInTaskbar = false };
        window.Show();
        var language = (ComboBox)window.Controls.Find("comboBoxLanguage", true).Single();
        SettingsChoices.SelectLanguage(language, chosen);
        Assert.AreEqual("fr", settings.Language);
        typeof(ComboBox).GetMethod("OnSelectionChangeCommitted", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(language, [EventArgs.Empty]);
        Assert.AreEqual(chosen, settings.Language);
        window.Close();
    }
}
