using System;
using System.Linq;
using BulkCrapUninstaller.Properties;
using Klocman.Extensions;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Factory.InfoAdders;

namespace BulkCrapUninstaller.Functions.ApplicationList
{

    internal static class DesktopDiscoverySettings
    {
        internal static string[] CustomProgramFiles(Settings settings) =>
            (settings.FoldersCustomProgramDirs ?? string.Empty).SplitNewlines(StringSplitOptions.RemoveEmptyEntries)
                .Select(path => path.Trim().Trim('"').Trim()).ToArray();

#nullable enable
        internal static ApplicationDiscoveryOptions Capture(Settings settings, IApplicationInfoCache? cache,
            CustomNotesManager? notes = null, Action<Exception>? reportNoteError = null)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            return new ApplicationDiscoveryOptions
            {
                ScanRegistry = settings.ScanRegistry,
                ScanDrives = settings.ScanDrives,
                ScanPreDefined = settings.ScanPreDefined,
                ScanSteam = settings.ScanSteam,
                ScanStoreApps = settings.ScanStoreApps,
                ScanOculus = settings.ScanOculus,
                ScanWinFeatures = settings.ScanWinFeatures,
                ScanWinUpdates = settings.ScanWinUpdates,
                ScanChocolatey = settings.ScanChocolatey,
                ScanScoop = settings.ScanScoop,
                AutoDetectCustomProgramFiles = settings.FoldersAutoDetect,
                AutoDetectScanRemovable = settings.FoldersScanRemovable,
                CustomProgramFiles = CustomProgramFiles(settings),
                Automation = new UninstallAutomationOptions
                {
                    Enabled = settings.QuietAutomatization,
                    KillStuck = settings.QuietAutomatizationKillStuck,
                    HelperExists = UninstallToolsGlobalConfig.UninstallerAutomatizerExists,
                    HelperPath = UninstallToolsGlobalConfig.UninstallerAutomatizerPath
                },
                AppInfoCache = cache,
                CustomNotes = notes,
                ReportNoteError = reportNoteError
            };
        }
#nullable restore
    }
}
