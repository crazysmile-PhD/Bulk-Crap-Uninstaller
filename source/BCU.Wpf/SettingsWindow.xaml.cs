using System;
using System.Windows;
using BCU.Wpf.Services;

namespace BCU.Wpf;

public partial class SettingsWindow : Window
{
    private readonly AppPreferences _preferences;

    public SettingsWindow(AppPreferences preferences)
    {
        _preferences = preferences ?? throw new ArgumentNullException(nameof(preferences));
        InitializeComponent();
        LanguageBox.SelectedValue = preferences.Language;
        QuietBox.IsChecked = preferences.PreferQuiet;
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var language = LanguageBox.SelectedValue as string ?? "zh-CN";
        var candidate = new AppPreferences { Language = language, PreferQuiet = QuietBox.IsChecked == true };
        try
        {
            candidate.Save();
            _preferences.Language = candidate.Language;
            _preferences.PreferQuiet = candidate.PreferQuiet;
            AppLocalization.Apply(candidate.Language);
            DialogResult = true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, AppLocalization.Text("SettingsSaveFailed"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
