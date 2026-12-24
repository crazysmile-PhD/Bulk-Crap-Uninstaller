/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using UninstallTools.Factory.InfoAdders;
using UninstallTools.Startup;

namespace UninstallTools.Factory
{

    public sealed class ApplicationDiscoveryOptions
    {
        // Full folder walks are optional for exports. The desktop fills
        // missing sizes after showing the inventory.
        public bool MeasureMissingSizes { get; init; }
        public bool LoadIcons { get; init; } = true;
        public bool ScanRegistry { get; init; } = true;
        // Drive discovery is an explicit search for unregistered programs.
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

        // Notes can fail to load or save without losing any discovered application.
        public Action<Exception>? ReportNoteError { get; init; }

        // Aggregate per pass, with no names, paths or application identifiers.
        public Action<string, int, TimeSpan>? ReportRuleTiming { get; init; }
#nullable restore
    }
}
