using System;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using BulkCrapUninstaller.Properties;
using Klocman.Forms.Tools;
using Klocman.Localising;

namespace BulkCrapUninstaller.Forms;

internal static class SettingsChoices
{
    internal static void AddLanguages(ComboBox box)
    {
        box.Items.Add(Localisable.DefaultLanguage);
        foreach (var culture in CultureConfigurator.SupportedLanguages.OrderBy(x => x.DisplayName))
            box.Items.Add(new ComboBoxWrapper<CultureInfo>(culture, x => x.DisplayName));
    }

    internal static void SelectLanguage(ComboBox box, string name)
    {
        var match = box.Items.OfType<ComboBoxWrapper<CultureInfo>>()
            .FirstOrDefault(x => x.WrappedObject.Name == name);
        if (match == null)
            box.SelectedIndex = 0;
        else
            box.SelectedItem = match;
    }

    internal static void AddEnumValues<T>(params ComboBox[] boxes) where T : struct, Enum
    {
        foreach (var value in Enum.GetValues<T>())
        {
            var item = new LocalisedEnumWrapper(value);
            foreach (var box in boxes)
                box.Items.Add(item);
        }
    }

    internal static void SelectEnumValue(ComboBox box, Enum value)
    {
        var match = box.Items.Cast<LocalisedEnumWrapper>().FirstOrDefault(x => x.TargetEnum.Equals(value));
        if (match != null && !match.Equals(box.SelectedItem))
            box.SelectedItem = match;
    }
}
