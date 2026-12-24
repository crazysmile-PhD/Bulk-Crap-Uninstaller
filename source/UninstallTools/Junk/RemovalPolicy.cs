#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using Klocman;
using UninstallTools.Junk.Containers;
using UninstallTools.Junk.Finders.Registry;

namespace UninstallTools.Junk;

// Scanners only nominate candidates. All entry points use this decision before
// offering a row and again with current information before applying the selection.
internal sealed class RemovalPolicy(IEnumerable<ApplicationUninstallerEntry> inventory, IEnumerable<string> programRoots)
{
    private readonly CleanupOwnership _owners = new(inventory);
    private readonly RemovalLocations _locations = new(programRoots);

    internal bool CanRemoveFolder(ApplicationUninstallerEntry entry) =>
        entry.UninstallerKind == UninstallerType.SimpleDelete && !entry.IsProtected &&
        _locations.Allows(entry.InstallLocation, directory: true) && _owners.HasExclusiveFolder(entry) &&
        !UninstallToolsGlobalConfig.IsSystemDirectory(entry.InstallLocation);

    internal bool Allows(IJunkResult item)
    {
        if (item.Application?.IsProtected == true || item.Application?.Package != null || !_owners.CanRemove(item)) return false;
        if (item.Source is FileRegistration &&
            (item.Application is not { } owner || !_locations.Allows(owner.InstallLocation, directory: true) ||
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
