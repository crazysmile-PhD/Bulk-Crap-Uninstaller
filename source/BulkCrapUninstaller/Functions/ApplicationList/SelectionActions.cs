using System.Collections.Generic;
using System.Linq;
using Klocman.Extensions;
using UninstallTools;

namespace BulkCrapUninstaller.Functions.ApplicationList;

// Context-menu availability only. The uninstall workflow still validates each target.
internal sealed class SelectionActions
{
    internal bool Uninstall { get; }
    internal bool QuietUninstall { get; }
    internal bool ManualUninstall { get; }
    internal bool CopyProductCode { get; }
    internal bool CopyCommand { get; }
    internal bool UseMsiExec { get; }
    internal bool OpenInstallLocation { get; }
    internal bool OpenUninstallerLocation { get; }
    internal bool OpenSource { get; }
    internal bool OpenWebsite { get; }
    internal bool OpenInExplorer => OpenInstallLocation || OpenUninstallerLocation || OpenSource;
    internal IReadOnlyList<string> Executables { get; }

    internal SelectionActions(IReadOnlyList<ApplicationUninstallerEntry> selected)
    {
        foreach (var item in selected)
        {
            // Validity and command availability must belong to the same row.
            if (item.IsValid && item.UninstallPossible) Uninstall = true;
            if (item.IsValid && item.QuietUninstallPossible) QuietUninstall = true;
            if (item.IsValid || item.IsRegistered) ManualUninstall = true;
            if (item.UninstallPossible) CopyCommand = true;
            if (!item.BundleProviderKey.IsEmpty()) CopyProductCode = true;
            if (item.InstallLocation.IsNotEmpty()) OpenInstallLocation = true;
            if (item.UninstallerLocation.IsNotEmpty()) OpenUninstallerLocation = true;
            if (item.InstallSource.IsNotEmpty()) OpenSource = true;
            if (!OpenWebsite && item.GetAboutUri() != null) OpenWebsite = true;
        }

        ManualUninstall = ManualUninstall || CopyCommand || OpenInstallLocation || OpenUninstallerLocation;
        UseMsiExec = selected.Count == 1 && CopyProductCode;
        Executables = selected.Count == 1 ? selected[0].GetSortedExecutables().ToArray() : [];
    }
}
