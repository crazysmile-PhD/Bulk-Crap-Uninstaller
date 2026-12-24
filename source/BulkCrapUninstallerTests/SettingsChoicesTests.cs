using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using BulkCrapUninstaller;
using BulkCrapUninstaller.Forms;
using BulkCrapUninstaller.Properties;
using Klocman;
using Klocman.Forms.Tools;
using Klocman.Localising;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BulkCrapUninstallerTests;

[TestClass]
public sealed class SettingsChoicesTests
{
    [STATestMethod]
    public void WindowsUpdateIsASettingsLinkOutsideTheScanOptions()
    {
        using var window = new SettingsWindow();
        var link = window.Controls.Find("linkWindowsUpdateSettings", true).Single();
        Assert.IsInstanceOfType<LinkLabel>(link);
        Assert.IsInstanceOfType<TabPage>(link.Parent);
        var features = window.Controls.Find("checkBoxScanWinFeatures", true).Single();
        Assert.IsInstanceOfType<CheckBox>(features);
        Assert.IsInstanceOfType<GroupBox>(features.Parent);
        Assert.AreSame(link.Parent, features.Parent?.Parent);
        Assert.IsTrue(link.TabStop);
        Assert.IsFalse(string.IsNullOrWhiteSpace(link.Text));
        var command = SettingsWindow.CreateWindowsUpdateSettingsCommand();
        Assert.AreEqual("ms-settings:windowsupdate", command.FileName);
        Assert.IsTrue(command.UseShellExecute);
        Assert.AreEqual(string.Empty, command.Arguments);
        Assert.IsEmpty(command.ArgumentList);
    }

    [STATestMethod]
    public void LanguageListKeepsDefaultFirstAndMatchesExactCultureNames()
    {
        using var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        SettingsChoices.AddLanguages(box);
        Assert.AreEqual(-1, box.SelectedIndex);
        Assert.AreEqual(Localisable.DefaultLanguage, box.Items[0]);
        CollectionAssert.AreEqual(
            CultureConfigurator.SupportedLanguages.Select(c => c.DisplayName).OrderBy(name => name).ToArray(),
            box.Items.Cast<object>().Skip(1).Select(item => item.ToString()).ToArray());

        SettingsChoices.SelectLanguage(box, "en-US");
        var selected = Assert.IsInstanceOfType<ComboBoxWrapper<CultureInfo>>(box.SelectedItem);
        Assert.AreEqual("en-US", selected.WrappedObject.Name);
        SettingsChoices.SelectLanguage(box, "en-us");
        Assert.AreEqual(0, box.SelectedIndex);
        SettingsChoices.SelectLanguage(box, "en-GB");
        SettingsChoices.SelectLanguage(box, string.Empty);
        Assert.AreEqual(0, box.SelectedIndex);
    }

    [STATestMethod]
    public void SharedChoicesPreserveOrderAndDoNotRepeatSelectionEvents()
    {
        using var junk = new ComboBox();
        using var restore = new ComboBox();
        SettingsChoices.AddEnumValues<YesNoAsk>(junk, restore);
        foreach (var box in new[] { junk, restore })
            CollectionAssert.AreEqual(new[] { YesNoAsk.Ask, YesNoAsk.Yes, YesNoAsk.No },
                box.Items.Cast<LocalisedEnumWrapper>().Select(item => (YesNoAsk)item.TargetEnum).ToArray());

        var changeCount = 0;
        junk.SelectedIndexChanged += (_, _) => changeCount++;
        SettingsChoices.SelectEnumValue(junk, YesNoAsk.Yes);
        SettingsChoices.SelectEnumValue(junk, YesNoAsk.Yes);
        SettingsChoices.SelectEnumValue(junk, (YesNoAsk)999);
        Assert.AreEqual(1, changeCount);
        Assert.AreEqual(1, junk.SelectedIndex);
        Assert.AreEqual(-1, restore.SelectedIndex);
    }
}
