#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Klocman.Tools;
using Klocman.WindowsInstaller;
using UninstallTools.Factory;
using UninstallTools.Junk.Containers;
using UninstallTools.Junk.Finders;
using UninstallTools.Junk.Finders.Registry;

namespace UninstallTools.Junk;

internal static class RegistryRemoval
{
    private const StringComparison IgnoreCase = StringComparison.OrdinalIgnoreCase;
    private static readonly string[] RegistrationRoots = RegistryFactory.GetUninstallRoots()
        .Select(root => root.Hive.Name + "\\" + root.Path).ToArray();

    private static readonly string[] WindowsOwned =
    [
        "SYSTEM",
        @"SOFTWARE\Classes\Installer",
        @"SOFTWARE\Microsoft\Installer",
        @"SOFTWARE\Microsoft\RADAR",
        @"SOFTWARE\Microsoft\Tracing",
        @"SOFTWARE\Microsoft\Internet Explorer",
        @"SOFTWARE\Microsoft\Windows",
        @"SOFTWARE\Microsoft\Windows NT",
        @"SOFTWARE\Policies",
        "Installer"
    ];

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

        // Automatic protocol and App Paths removals require verified ownership.
        if (item.Source is OwnedRegistry) return OwnedRegistry.Matches(item);

        var key = RegistryTools.StripKeyRoot(path);
        var normalized = key.Replace(@"SOFTWARE\Wow6432Node\", @"SOFTWARE\", IgnoreCase);
        foreach (var root in WindowsOwned)
            if (Within(root, normalized) || (!value && Within(normalized, root))) return false;
        if (!path.StartsWith(@"HKEY_CURRENT_USER\SOFTWARE\", IgnoreCase) &&
            !path.StartsWith(@"HKEY_LOCAL_MACHINE\SOFTWARE\", IgnoreCase)) return false;
        if (item.Source is FileRegistration registration) return registration.Describes(item);
        if (item.Source is RegistryReviewHint hint)
        {
            if (!hint.Matches(item)) return false;
            if (hint.Association) return true;
        }
        return !Within(@"SOFTWARE\Classes", normalized) &&
               !Within(@"SOFTWARE\RegisteredApplications", normalized) &&
               !Within(@"SOFTWARE\Clients", normalized) &&
               !normalized.Equals(@"SOFTWARE\Wow6432Node", IgnoreCase);
    }

    private static bool Within(string root, string path) =>
        path.StartsWith(root, IgnoreCase) && (path.Length == root.Length || path[root.Length] == '\\');

    internal static void VerifyRegistration(RegistryKeyJunk item)
    {
        if (item.Source is RegistryReviewHint hint && !hint.Matches(item))
            throw new IOException($"Registry suggestion changed: {item.FullRegKeyPath}");
        if (item.Source is OwnedRegistry && !OwnedRegistry.Matches(item))
            throw new IOException($"Registry ownership changed: {item.FullRegKeyPath}");
        if (item.Source is RegistryNameHints)
        {
            using var leaf = item.OpenRegKey();
            if (item.Application == null || !RemovalPolicy.RegistrationRemoved(item.Application) ||
                !RegistryNameHints.IsPathlessLeaf(leaf))
                throw new IOException($"Registry suggestion changed: {item.FullRegKeyPath}");
            return;
        }
        if (item.Source is FileRegistration registration) registration.Verify(item);
        if (item.Source is TargetedReferences)
        {
            using var product = item.OpenRegKey();
            if (product == null || item.Application?.ConfirmedInstallLocation is not { } location ||
                !TargetedReferences.ReferencesOnly(product, location))
                throw new IOException($"Application settings changed: {item.FullRegKeyPath}");
            return;
        }
        if (!IsRegistration(item.FullRegKeyPath)) return;
        var app = item.Application;
        using var key = item.OpenRegKey();
        if (!Allows(item) || app == null || !RegisteredAction.Matches(app, key) ||
            app.Registration is not { Protected: false } registrationData ||
            ((app.UninstallerKind == UninstallerType.Msiexec || registrationData.Installer) &&
             (app.BundleProviderKey == Guid.Empty || !MsiProduct.IsMissing(app.BundleProviderKey))))
            throw new IOException($"Cannot verify ownership of uninstall registration {item.FullRegKeyPath}.");
    }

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
