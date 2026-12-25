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

    internal static ProcessStartInfo ScheduledTasks() => Console("taskschd.msc");
    internal static ProcessStartInfo Services() => Console("services.msc");

    private static ProcessStartInfo Console(string snapIn)
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "mmc.exe")) { UseShellExecute = false };
        start.ArgumentList.Add(Path.Combine(Environment.SystemDirectory, snapIn));
        return start;
    }

    internal static bool IsDrivePath(string? path) =>
        path is { Length: >= 3 } && char.IsAsciiLetter(path[0]) && path[1] == ':' &&
        path[2] is '\\' or '/' && !path.AsSpan(3).ContainsAny(':', '"', '\0');

    // An inventory value is data, even when the user clicks Open folder. Never
    // hand it to ShellExecute as a command, URI, file association or relative path.
    internal static ProcessStartInfo OpenDirectory(string path)
    {
        var directory = ExplorerPath(path);
        if (!Directory.Exists(directory)) throw new DirectoryNotFoundException(directory);
        var start = Explorer();
        start.ArgumentList.Add(directory);
        return start;
    }

    internal static ProcessStartInfo ShowInExplorer(string path)
    {
        var start = Explorer();
        start.Arguments = $"/select,\"{ExplorerPath(path)}\"";
        return start;
    }

    private static ProcessStartInfo Explorer()
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (!IsDrivePath(windows)) throw new DirectoryNotFoundException();
        return new ProcessStartInfo(Path.Combine(windows, "explorer.exe")) { UseShellExecute = false };
    }

    private static string ExplorerPath(string path)
    {
        if (!IsDrivePath(path)) throw new ArgumentException("Expected an absolute drive path.", nameof(path));
        return Path.GetFullPath(path);
    }
}
