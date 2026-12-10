using System;
using System.IO;
using System.Text.Json;

namespace BCU.Wpf.Services;

public sealed class AppPreferences
{
    public string Language { get; set; } = "zh-CN";
    public bool PreferQuiet { get; set; }

    private static string SettingsPath
    {
        get
        {
            var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(root)) throw new IOException("The user configuration directory is unavailable.");
            return Path.Combine(root, "BCUninstaller", "settings.json");
        }
    }

    public static AppPreferences Load(out string warning)
    {
        warning = null;
        try
        {
            var path = SettingsPath;
            if (!File.Exists(path)) return new AppPreferences();
            var settings = JsonSerializer.Deserialize<AppPreferences>(File.ReadAllText(path)) ?? new AppPreferences();
            if (settings.Language is not ("zh-CN" or "en"))
            {
                warning = "Unsupported language in settings; using Simplified Chinese.";
                settings.Language = "zh-CN";
            }
            return settings;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or System.Security.SecurityException)
        {
            warning = "Could not load settings; defaults are in use: " + ex.Message;
            return new AppPreferences();
        }
    }

    public void Save()
    {
        if (Language is not ("zh-CN" or "en")) throw new ArgumentException("Unsupported interface language.", nameof(Language));
        var path = SettingsPath;
        var directory = Path.GetDirectoryName(path) ?? throw new IOException("Invalid settings path.");
        Directory.CreateDirectory(directory);
        var temporary = Path.Combine(directory, "settings-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temporary, path, true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}
