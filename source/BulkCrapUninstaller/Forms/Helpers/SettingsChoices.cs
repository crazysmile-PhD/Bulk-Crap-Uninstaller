using System;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using BulkCrapUninstaller.Properties;

namespace BulkCrapUninstaller.Forms;

internal static class SettingsChoices
{
    internal static void AddLanguages(ComboBox box)
    {
        box.Items.Add(Localisable.DefaultLanguage);
        foreach (var culture in CultureConfigurator.SupportedLanguages.OrderBy(x => x.DisplayName))
            box.Items.Add(new Choice<CultureInfo>(culture, x => x.DisplayName));
    }

    internal static void SelectLanguage(ComboBox box, string name)
    {
        var options = box.Items.OfType<Choice<CultureInfo>>().ToArray();
        var match = options.FirstOrDefault(x => x.Value.Name == name);
        if (match == null && !string.IsNullOrEmpty(name))
        {
            try
            {
                var parent = CultureInfo.GetCultureInfo(name, predefinedOnly: true).Parent;
                while (match == null && parent != CultureInfo.InvariantCulture)
                {
                    match = options.FirstOrDefault(x => x.Value.Name == parent.Name);
                    parent = parent.Parent;
                }
            }
            catch (CultureNotFoundException) { /* Default to the Windows language. */ }
        }
        if (match == null)
            box.SelectedIndex = 0;
        else
            box.SelectedItem = match;
    }

    internal static void AddEnumValues<T>(params ComboBox[] boxes) where T : struct, Enum
    {
        foreach (var value in Enum.GetValues<T>())
        {
            var item = new Choice<T>(value, static x => x.GetLocalisedName());
            foreach (var box in boxes)
                box.Items.Add(item);
        }
    }

    internal static void SelectEnumValue<T>(ComboBox box, T value) where T : struct, Enum
    {
        var match = box.Items.Cast<Choice<T>>().FirstOrDefault(x => x.Value.Equals(value));
        if (match != null && !match.Equals(box.SelectedItem))
            box.SelectedItem = match;
    }
}
