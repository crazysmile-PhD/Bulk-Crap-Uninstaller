using System;
using System.Collections.Generic;
using UninstallTools;

namespace BCU.Wpf;

// One generation of discovery results and the filter calculated from those results.
internal sealed class InventorySnapshot
{
    internal static readonly InventorySnapshot Empty = new(Array.Empty<ApplicationUninstallerEntry>(), false, null);

    internal InventorySnapshot(IReadOnlyList<ApplicationUninstallerEntry> entries, bool complete,
        HashSet<ApplicationUninstallerEntry> matches)
    {
        Entries = entries;
        Complete = complete;
        Matches = matches;
    }

    internal IReadOnlyList<ApplicationUninstallerEntry> Entries { get; }
    internal bool Complete { get; }
    internal HashSet<ApplicationUninstallerEntry> Matches { get; }

    internal InventorySnapshot WithMatches(HashSet<ApplicationUninstallerEntry> matches) =>
        new(Entries, Complete, matches);
}
