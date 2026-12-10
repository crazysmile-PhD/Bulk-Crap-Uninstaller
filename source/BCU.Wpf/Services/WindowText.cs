using System.Globalization;

namespace BCU.Wpf.Services;

// These windows are modal, so the selected language cannot change while one is open.
internal static class WindowText
{
    public static string T(string chinese, string english) =>
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "en" ? english : chinese;
}
