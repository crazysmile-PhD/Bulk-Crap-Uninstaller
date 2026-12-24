#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using Klocman;
using UninstallTools.Junk.Containers;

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
        if (item.Application?.IsProtected == true || !_owners.CanRemove(item)) return false;
        return item switch
        {
            FileSystemJunk file => _locations.Allows(file.ReviewedPath, file.Path is DirectoryInfo),
            RegistryKeyJunk key => RegistryRemoval.Allows(key),
            StartupJunkNode startup => startup.Entry.CommandFilePath is { Length: > 0 } executable &&
                                       _locations.Allows(executable, directory: false),
            _ => item is JunkResultBase
        };
    }
}
