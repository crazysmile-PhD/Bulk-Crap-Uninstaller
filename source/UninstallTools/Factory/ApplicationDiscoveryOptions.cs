using System;
using System.Collections.Generic;
using UninstallTools.Factory.InfoAdders;
using UninstallTools.Startup;

namespace UninstallTools.Factory
{

    public sealed class ApplicationDiscoveryOptions
    {
        public bool MeasureMissingSizes { get; init; }
        public bool LoadIcons { get; init; } = true;
        public bool ScanRegistry { get; init; } = true;
        public bool ScanDrives { get; init; }
        public bool ScanSteam { get; init; } = true;
        public bool ScanStoreApps { get; init; } = true;
        public bool ScanOculus { get; init; } = true;
        public bool ScanWinFeatures { get; init; } = true;
        public bool ScanChocolatey { get; init; } = true;
        public bool ScanScoop { get; init; } = true;
        public bool AutoDetectCustomProgramFiles { get; init; }

        public bool AutoDetectScanRemovable { get; init; }

        public IReadOnlyCollection<string> CustomProgramFiles { get; init; } = Array.Empty<string>();
        public bool GenerateQuietCommands { get; init; }
        public IReadOnlyCollection<StartupDiscoverySource> StartupSources { get; init; } = StartupManager.CreateDefaultSources();

#nullable enable

        public IApplicationInfoCache? AppInfoCache { get; init; }

        public CustomNotesManager? CustomNotes { get; init; }

        public Action<Exception>? ReportNoteError { get; init; }

        public Action<string, int, TimeSpan>? ReportRuleTiming { get; init; }
#nullable restore
    }
}
