#nullable enable
using System;
using System.Globalization;
using System.IO;
using Klocman.Extensions;
using Microsoft.Win32;
using UninstallTools.Junk;
using UninstallTools.Junk.Containers;
using static UninstallTools.Factory.RegistryFactory;

namespace UninstallTools.Factory;

// Capture the publisher's values before any inventory enrichment. Comparing a generated
// quiet command or a guessed path with the registration would reject legitimate actions.
internal sealed record RegisteredAction(string Path, string? Name, string? Publisher, string? Version,
    string? InstallLocation, string? Command, string? QuietCommand, string? ModifyCommand, string? Product,
    bool Protected, bool NoModify, bool Installer)
{
    internal static RegisteredAction Read(RegistryKey key) =>
        new(key.Name, key.GetStringSafe(RegistryNameDisplayName), key.GetStringSafe(RegistryNamePublisher),
            key.GetStringSafe(RegistryNameDisplayVersion), key.GetStringSafe(RegistryNameInstallLocation),
            key.GetStringSafe(RegistryNameUninstallString), key.GetStringSafe(RegistryNameQuietUninstallString),
            key.GetStringSafe(RegistryNameModifyPath), key.GetStringSafe(RegistryNameBundleProviderKey),
            GetProtectedFlag(key), Flag(key, "NoModify"), Flag(key, RegistryNameWindowsInstaller));

    private static bool Flag(RegistryKey key, string name) =>
        Convert.ToInt32(key.GetValue(name, 0), CultureInfo.InvariantCulture) != 0;

    internal static bool Matches(ApplicationUninstallerEntry entry, RegistryKey? key)
    {
        if (key == null || !entry.IsRegistered || entry.Registration is not { } expected ||
            string.IsNullOrEmpty(entry.RegistryPath) ||
            !string.Equals(expected.Path, RegistryKeyJunk.CanonicalPath(entry.RegistryPath), StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(key.GetKeyName(), entry.RegistryKeyName, StringComparison.OrdinalIgnoreCase) ||
            !RegistryRemoval.IsRegistration(expected.Path)) return false;
        return Read(key) == expected;
    }

    internal static void VerifyBeforeLaunch(ApplicationUninstallerEntry entry)
    {
        if (!entry.IsRegistered) return;
        using var key = entry.OpenRegKey();
        if (!Matches(entry, key))
            throw new IOException("This application's registration has changed. Refresh the application list.");
    }
}
