using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Klocman;

internal static class DiagnosticLog
{
    private const int MaxLogBytes = 512 * 1024;
    private static readonly string[] Applications =
    [
        "BCUninstaller", "UninstallerAutomatizer", "OculusHelper", "ScriptHelper", "SteamHelper",
        "StoreAppHelper", "UniversalUninstaller"
    ];

    internal static void WriteRecent(TextWriter output, string logs)
    {
        if (!Path.IsPathFullyQualified(logs)) return;
        byte[]? buffer = null;
        foreach (var item in Applications.Select(app => (App: app, File: new FileInfo(Path.Combine(logs, app + ".log"))))
                     .Where(item => item.File.Exists).OrderByDescending(item => item.File.LastWriteTimeUtc).Take(5))
        {
            string text;
            try
            {
                if (FileSystemGuard.HasLink(item.File.FullName)) continue;
                using var stream = item.File.Open(FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                var offset = Math.Max(0, stream.Length - MaxLogBytes);
                stream.Position = offset;
                buffer ??= new byte[MaxLogBytes];
                var read = stream.ReadAtLeast(buffer, MaxLogBytes, false);
                text = Encoding.UTF8.GetString(buffer, 0, read);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            output.WriteLine($"[{item.App}]");
            foreach (var line in text.AsSpan().EnumerateLines())
                WriteEvent(output, line.TrimStart('\uFEFF'));
        }
    }

    // Reconstruct a small vocabulary of events. Copying arbitrary lines and trying
    // to redact secrets afterwards would still expose paths and command arguments.
    private static void WriteEvent(TextWriter output, ReadOnlySpan<char> line)
    {
        if (line.Length >= 11 && line.Slice(8, 3) is " - ") line = line[11..];
        if (line is "Application startup")
        {
            output.WriteLine("Application startup");
            return;
        }

        const string prefix = "[Performance] Factory ", separator = " took ", suffix = "ms to finish";
        if (!line.StartsWith(prefix, StringComparison.Ordinal) || !line.EndsWith(suffix, StringComparison.Ordinal)) return;
        var split = line.IndexOf(separator, StringComparison.Ordinal);
        if (split <= prefix.Length || split + separator.Length >= line.Length - suffix.Length) return;
        var factory = line[prefix.Length..split];
        if (factory is not ("RegistryFactory" or "DirectoryFactory" or "ChocolateyFactory" or "OculusFactory" or
            "PredefinedFactory" or "ScoopFactory" or "ScriptFactory" or "SteamFactory" or "StoreAppFactory" or
            "WindowsFeatureFactory")) return;
        if (uint.TryParse(line[(split + separator.Length)..^suffix.Length], NumberStyles.None, CultureInfo.InvariantCulture, out var ms))
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{factory} {ms} ms"));
    }
}
