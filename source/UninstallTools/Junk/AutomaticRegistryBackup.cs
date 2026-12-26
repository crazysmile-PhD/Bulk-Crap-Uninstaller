using System;
using System.IO;
using Klocman;
using Klocman.Tools;
using UninstallTools.Junk.Containers;

namespace UninstallTools.Junk;

internal static class AutomaticRegistryBackup
{
    internal static string Save(RegistryKeyJunk item) => Save(item, Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BCUninstaller", "Registry Backups"));

    internal static string Save(RegistryKeyJunk item, string directory)
    {
        if (!Path.IsPathFullyQualified(directory) || FileSystemGuard.HasLink(directory))
            throw new IOException("Cannot use an unverified registry backup folder.");
        Directory.CreateDirectory(directory);
        if (FileSystemGuard.HasLink(directory) || FileSystemGuard.ReadIdentity(directory, true) is not { } identity)
            throw new IOException("Cannot verify the registry backup folder.");
        using var folder = FileSystemGuard.OpenReviewed(directory, true, identity, removing: false);

        var label = PathTools.SanitizeFileName(item.Application?.DisplayName ?? item.RegKeyName);
        if (label.Length > 48) label = label[..48];
        var path = Path.Combine(directory, FormattableString.Invariant(
            $"{DateTime.UtcNow:yyyyMMdd-HHmmss}Z {label} {Guid.NewGuid():N}.reg"));
        RegistryBackup.ExportVerified(path, item.FullRegKeyPath, (item as RegistryValueJunk)?.ValueName);
        if (FileSystemGuard.HasLink(path) || !FileSystemGuard.IsCanonicalPath(path) ||
            FileSystemGuard.ReadIdentity(path, false) is not { Size: > 0 })
            throw new IOException("Cannot verify the published registry backup.");
        return path;
    }
}
