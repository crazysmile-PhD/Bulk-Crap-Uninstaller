#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using BulkCrapUninstaller.Properties;
using Klocman;

namespace BulkCrapUninstaller;

internal static class CultureConfigurator
{
    private static readonly Lazy<IReadOnlyList<CultureInfo>> Languages = new(FindTranslations);
    internal static IReadOnlyList<CultureInfo> SupportedLanguages => Languages.Value;

    // Only the language picker needs a directory listing. ResourceManager already understands
    // regional fallbacks (for example zh-TW -> zh-Hant and pt-PT -> pt).
    private static IReadOnlyList<CultureInfo> FindTranslations()
    {
        var languages = new List<CultureInfo> { CultureInfo.GetCultureInfo("en-US") };
        try
        {
            foreach (var directory in Directory.EnumerateDirectories(AppContext.BaseDirectory))
            {
                if (!File.Exists(Path.Combine(directory, "BCUninstaller.resources.dll"))) continue;
                try
                {
                    var culture = CultureInfo.GetCultureInfo(Path.GetFileName(directory), predefinedOnly: true);
                    if (culture.Name != "en-US") languages.Add(culture);
                }
                catch (CultureNotFoundException) { /* Ignore directories unrelated to a supported locale. */ }
            }
        }
        catch (Exception ex) when (ExternalFailure.Access(ex)) { System.Diagnostics.Trace.WriteLine(ex); }
        return languages;
    }

    internal static void SetupCulture()
    {
        var preference = Settings.Default.Language;
        if (string.IsNullOrEmpty(preference)) return;
        CultureInfo culture;
        try { culture = CultureInfo.GetCultureInfo(preference, predefinedOnly: true); }
        catch (CultureNotFoundException) { return; }
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentUICulture = culture;
    }
}
