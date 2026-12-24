using System;
using System.IO;
using System.Text.Json;

namespace Klocman;

// Discovery and the deletion guard must agree on ownership. Do not search the
// working directory for executables, load profiles or run shims to locate packages.
internal static class PackageLocations
{
    internal static string Chocolatey => Root(Environment.GetEnvironmentVariable("ChocolateyInstall"),
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "chocolatey");

    internal static (string User, string Global) Scoop() => Scoop(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        Environment.GetEnvironmentVariable("XDG_CONFIG_HOME"),
        Environment.GetEnvironmentVariable("SCOOP"),
        Environment.GetEnvironmentVariable("SCOOP_GLOBAL"));

    internal static (string User, string Global) Scoop(string home, string common, string? configHome,
        string? userOverride, string? globalOverride)
    {
        // Match Scoop's own precedence. Environment variables win over both config
        // files. A portable installation reads its own config instead of XDG.
        var user = Root(userOverride, home, "scoop");
        var global = Root(globalOverride, common, "scoop");
        var config = Path.Combine(user, "config.json");
        if (!File.Exists(config)) config = Path.Combine(Root(configHome, home, ".config"), "scoop", "config.json");
        if (!File.Exists(config)) return (user, global);
        if (FileSystemGuard.HasLink(config)) throw new IOException("The Scoop configuration is redirected.");
        using var stream = File.OpenRead(config);
        if (stream.Length > 1024 * 1024) throw new InvalidDataException("Scoop configuration is too large.");
        using var document = JsonDocument.Parse(stream);
        if (document.RootElement.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Invalid Scoop configuration.");
        foreach (var property in document.RootElement.EnumerateObject())
        {
            if (property.Value.ValueKind != JsonValueKind.String) continue;
            if (string.IsNullOrEmpty(userOverride) && property.Name.Equals("root_path", StringComparison.OrdinalIgnoreCase))
                user = Root(property.Value.GetString(), home, "scoop");
            if (string.IsNullOrEmpty(globalOverride) && property.Name.Equals("global_path", StringComparison.OrdinalIgnoreCase))
                global = Root(property.Value.GetString(), common, "scoop");
        }
        return (user, global);
    }

    private static string Root(string? configured, string parent, string child)
    {
        var root = string.IsNullOrEmpty(configured) ? Path.Combine(parent, child) : configured;
        if (!Path.IsPathFullyQualified(root) || !char.IsAsciiLetter(root[0]) || root[1] != ':' ||
            root.AsSpan(2).ContainsAny(':', '"', '\0'))
            throw new InvalidDataException("Expected an absolute local package directory.");
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        return Path.GetDirectoryName(root) != null ? root :
            throw new InvalidDataException("A drive root cannot be a package directory.");
    }
}
