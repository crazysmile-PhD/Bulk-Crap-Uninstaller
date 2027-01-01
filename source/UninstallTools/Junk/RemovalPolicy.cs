#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using Klocman;
using Klocman.Tools;
using Klocman.WindowsInstaller;
using UninstallTools.Junk.Containers;
using UninstallTools.Junk.Finders;
using UninstallTools.Junk.Finders.Registry;
using UninstallTools.Junk.Finders.Drive;
using UninstallTools.Junk.Finders.Misc;

namespace UninstallTools.Junk;

internal sealed class RemovalPolicy(IEnumerable<ApplicationUninstallerEntry> inventory, IEnumerable<string> programRoots,
    bool afterUninstall = false, IReadOnlyDictionary<string, FileSystemGuard.Identity>? removedFiles = null)
{
    private readonly CleanupOwnership _owners = new(inventory);
    private readonly RemovalLocations _locations = new(programRoots);

    internal bool CanRemoveFolder(ApplicationUninstallerEntry entry) =>
        entry.UninstallerKind == UninstallerType.SimpleDelete && !entry.IsProtected &&
        _locations.Allows(entry.ConfirmedInstallLocation, directory: true) && _owners.HasExclusiveFolder(entry) &&
        !UninstallToolsGlobalConfig.IsSystemDirectory(entry.ConfirmedInstallLocation);

    internal bool IsWholeInstallation(FileSystemJunk folder) =>
        folder.Source is InstallLocationScanner && folder.Path is DirectoryInfo &&
        folder.Application is { } app && PathTools.PathsEqual(folder.ReviewedPath, app.ConfirmedInstallLocation) &&
        _owners.HasExclusiveFolder(app) && RegistrationRemoved(app);

    internal static bool CanSuggestByName(ApplicationUninstallerEntry target) =>
        !target.IsProtected && target.Package == null &&
        target.UninstallerKind is not (UninstallerType.WindowsFeature or UninstallerType.StoreApp or UninstallerType.Steam or UninstallerType.Oculus) &&
        RegistrationRemoved(target);

    internal static bool RegistrationRemoved(ApplicationUninstallerEntry app) =>
        app is { IsRegistered: true, RegistryPath: { Length: > 0 } key } &&
        RegistryRemoval.IsRegistration(RegistryKeyJunk.CanonicalPath(key)) && app.IsRegistryKeyDefinitelyMissing() &&
        (app.UninstallerKind != UninstallerType.Msiexec || app.CanGenerateMsiCommand && MsiProduct.IsMissing(app.BundleProviderKey));

    internal bool Allows(IJunkResult item)
    {
        if (item.Application?.IsProtected == true || item.Application?.Package != null || !_owners.CanRemove(item)) return false;
        if (afterUninstall && item.Application is { IsRegistered: true } removed &&
            removed.UninstallerKind is not (UninstallerType.Steam or UninstallerType.Oculus) && !RegistrationRemoved(removed))
            return false;
        if (item.Source is ApplicationDataHints && (item.Application == null || !CanSuggestByName(item.Application) ||
            item is FileSystemJunk { Path: FileInfo hint } && !ApplicationDataHints.CanReviewFile(hint)))
            return false;
        if (item.Source is VerifiedCache cache && (item is not FileSystemJunk residue || !cache.Describes(residue, removedFiles)))
            return false;
        if (item.Source is ProfileFile profile && (item is not FileSystemJunk data || !profile.Describes(data)))
            return false;
        if (item.Source is FactoryFile original && (item is not FileSystemJunk copy || !original.Describes(copy)))
            return false;
        if (item is FileSystemJunk folder && item.Application is { ConfirmedInstallLocation: null, InstallLocation: { } guess } &&
            (PathTools.IsFilesystemPathInsideBasePath(guess, folder.ReviewedPath, true) ||
             PathTools.IsFilesystemPathInsideBasePath(folder.ReviewedPath, guess, true))) return false;
        if (item.Source is ShortcutTarget shortcut)
        {
            if (item is not FileSystemJunk link || !shortcut.Describes(link)) return false;
            if (shortcut.ProductCode != Guid.Empty)
                return MsiProduct.IsMissing(shortcut.ProductCode) && _locations.Allows(link.ReviewedPath, directory: false);
        }
        if (item.Source is OwnedRegistry &&
            (item.Application is not { } registryOwner || (registryOwner.CapturedRegistryRoot ?? registryOwner.ConfirmedInstallLocation) is not { } root ||
             !_locations.Allows(root, directory: true) || !_owners.HasExclusiveFolder(registryOwner, root))) return false;
        if (item.Source is FileRegistration or ShortcutTarget or TargetedReferences &&
            (item.Application is not { } owner || !_locations.Allows(owner.ConfirmedInstallLocation, directory: true) ||
             !_owners.HasExclusiveFolder(owner))) return false;
        return item switch
        {
            FileSystemJunk file => _locations.Allows(file.ReviewedPath, file.Path is DirectoryInfo),
            RegistryKeyJunk key => RegistryRemoval.Allows(key),
            StartupJunkNode startup => startup.Application is { } ownerApp && startup.Entry.BelongsTo(ownerApp) &&
                startup.Entry.CanRemove(_locations),
            _ => false
        };
    }
}
