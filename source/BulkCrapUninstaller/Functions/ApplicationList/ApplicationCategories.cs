using System.Collections.Generic;
using UninstallTools;

namespace BulkCrapUninstaller.Functions.ApplicationList;

// The sidebar and legend describe the full inventory, even while a search hides rows.
internal readonly struct ApplicationCategories
{
    internal bool StoreApps { get; }
    internal bool WindowsFeatures { get; }
    internal bool Orphans { get; }
    internal bool Protected { get; }
    internal bool SystemComponents { get; }
    internal bool Updates { get; }
    internal bool Invalid { get; }
    internal bool Tweaks { get; }

    internal ApplicationCategories(IEnumerable<ApplicationUninstallerEntry> entries)
    {
        foreach (var entry in entries)
        {
            if (entry.UninstallerKind == UninstallerType.StoreApp) StoreApps = true;
            if (entry.UninstallerKind == UninstallerType.WindowsFeature) WindowsFeatures = true;
            if (entry.IsOrphaned) Orphans = true;
            if (entry.IsProtected) Protected = true;
            if (entry.SystemComponent) SystemComponents = true;
            if (entry.IsUpdate) Updates = true;
            if (!entry.IsValid) Invalid = true;
            if (!Tweaks && entry.IsScriptTweak) Tweaks = true;
        }
    }
}
