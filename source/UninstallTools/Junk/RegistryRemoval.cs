#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Linq;
using Klocman.Extensions;
using Klocman.Tools;
using Klocman.WindowsInstaller;
using UninstallTools.Factory;
using UninstallTools.Junk.Containers;

namespace UninstallTools.Junk;

// Registry names can contain slashes and trailing spaces. Never parse them as file paths.
internal static class RegistryRemoval
{
    private const StringComparison IgnoreCase = StringComparison.OrdinalIgnoreCase;
    private static readonly string[] RegistrationRoots = RegistryFactory.GetUninstallRoots()
        .Select(root => root.Hive.Name + "\\" + root.Path).ToArray();

    internal static bool IsRegistration(string path)
    {
        var parent = RegistryKeyJunk.ParentOf(path);
        return parent != null && path[^1] != '\\' && RegistrationRoots.Contains(parent, StringComparer.OrdinalIgnoreCase);
    }

    internal static bool Allows(RegistryKeyJunk item)
    {
        var path = item.FullRegKeyPath;
        var value = item is RegistryValueJunk;
        var parent = RegistryKeyJunk.ParentOf(path);
        if (parent == null || !value && RegistryKeyJunk.ParentOf(parent) == null) return false;
        foreach (var root in RegistrationRoots)
        {
            if (Within(path, root)) return false;
            if (Within(root, path))
                return !value && IsRegistration(path) && item.Application is { IsRegistered: true, IsProtected: false } app &&
                       !string.IsNullOrWhiteSpace(app.RegistryPath) &&
                       string.Equals(RegistryKeyJunk.CanonicalPath(app.RegistryPath), path, IgnoreCase) &&
                       string.Equals(item.RegKeyName, app.RegistryKeyName, IgnoreCase);
        }

        // Installer bookkeeping belongs to Windows. These checks also cover paths
        // nominated indirectly by software, COM and registered-application scanners.
        var key = RegistryTools.StripKeyRoot(path);
        var normalized = key.Replace(@"SOFTWARE\Wow6432Node\", @"SOFTWARE\", IgnoreCase);
        if (Within(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Installer", normalized) ||
            Within(@"SOFTWARE\Classes\Installer", normalized) ||
            Within(@"SOFTWARE\Microsoft\Installer", normalized) ||
            Within("Installer", normalized)) return false;
        if (value) return true;
        return !Within(normalized, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Installer") &&
               !Within(normalized, @"SOFTWARE\Classes\Installer") &&
               !Within(normalized, @"SOFTWARE\RegisteredApplications") &&
               !Within(normalized, @"SYSTEM\CurrentControlSet\Services") &&
               !normalized.Equals(@"SOFTWARE\Wow6432Node", IgnoreCase);
    }

    private static bool Within(string root, string path) =>
        path.StartsWith(root, IgnoreCase) && (path.Length == root.Length || path[root.Length] == '\\');

    internal static void VerifyRegistration(RegistryKeyJunk item)
    {
        if (!IsRegistration(item.FullRegKeyPath)) return;
        var app = item.Application;
        using var key = item.OpenRegKey();
        if (!Allows(item) || app == null || key == null ||
            RegistryFactory.GetProtectedFlag(key) ||
            !string.Equals(key.GetStringSafe(RegistryFactory.RegistryNameDisplayName) ?? string.Empty,
                app.RawDisplayName ?? string.Empty, StringComparison.Ordinal) ||
            ((app.UninstallerKind == UninstallerType.Msiexec ||
              Convert.ToInt32(key.GetValue(RegistryFactory.RegistryNameWindowsInstaller), CultureInfo.InvariantCulture) != 0) &&
             (app.BundleProviderKey == Guid.Empty || !MsiProduct.IsMissing(app.BundleProviderKey))))
            throw new IOException($"Cannot verify ownership of uninstall registration {item.FullRegKeyPath}.");
    }

    // The dedicated UI can only request an exact uninstall key from the current
    // inventory. All other cleanup paths still require a scanner nomination.
    internal static IEnumerable<IJunkResult> Registrations(InventorySnapshot source,
        IReadOnlyList<ApplicationUninstallerEntry> targets)
    {
        var inventory = new HashSet<ApplicationUninstallerEntry>(source.Entries, ReferenceEqualityComparer.Instance);
        foreach (var app in targets)
        {
            if (!inventory.Remove(app) || !app.IsRegistered || app.IsProtected || string.IsNullOrWhiteSpace(app.RegistryPath))
                throw new IOException("The selected registration cannot be verified.");
            var item = new RegistryKeyJunk(app.RegistryPath, app, null);
            if (!IsRegistration(item.FullRegKeyPath) || !Allows(item))
                throw new IOException($"Not a removable uninstall registration: {app.RegistryPath}");
            yield return item;
        }
    }
}
