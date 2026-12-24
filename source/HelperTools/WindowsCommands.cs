using System;
using System.Diagnostics;
using System.IO;

namespace Klocman;

internal static class WindowsCommands
{
    // Windows still places the built-in PowerShell host here on Windows 11.
    internal static string PowerShell => Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");

    internal static ProcessStartInfo InstalledApps() => new("ms-settings:appsfeatures") { UseShellExecute = true };
    internal static ProcessStartInfo WindowsUpdate() => new("ms-settings:windowsupdate") { UseShellExecute = true };
    internal static ProcessStartInfo SystemProtection() =>
        new(Path.Combine(Environment.SystemDirectory, "SystemPropertiesProtection.exe")) { UseShellExecute = false };

    internal static ProcessStartInfo ShowInExplorer(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (path.Contains('"', StringComparison.Ordinal)) throw new ArgumentException("Invalid path.", nameof(path));
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (!Path.IsPathFullyQualified(windows)) throw new DirectoryNotFoundException();
        return new ProcessStartInfo(Path.Combine(windows, "explorer.exe"), $"/select,\"{Path.GetFullPath(path)}\"")
            { UseShellExecute = false };
    }
}
