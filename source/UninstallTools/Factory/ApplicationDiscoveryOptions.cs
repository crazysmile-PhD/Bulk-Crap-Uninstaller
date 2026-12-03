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
    /// <summary>Sources to include in one application-discovery operation.</summary>
    public sealed class ApplicationDiscoveryOptions
    {
        public bool ScanRegistry { get; init; } = true;
        public bool ScanDrives { get; init; } = true;
        public bool ScanPreDefined { get; init; } = true;
        public bool ScanSteam { get; init; } = true;
        public bool ScanStoreApps { get; init; } = true;
        public bool ScanOculus { get; init; } = true;
        public bool ScanWinFeatures { get; init; } = true;
        public bool ScanWinUpdates { get; init; } = true;
        public bool ScanChocolatey { get; init; } = true;
        public bool ScanScoop { get; init; } = true;
        public bool AutoDetectCustomProgramFiles { get; init; }
        /// <summary>Include removable drives when detecting custom program directories.</summary>
        public bool AutoDetectScanRemovable { get; init; }
        /// <summary>User-defined program directories for this discovery operation.</summary>
        public IReadOnlyCollection<string> CustomProgramFiles { get; init; } = Array.Empty<string>();
        public UninstallAutomationOptions Automation { get; init; } = new();
        public IReadOnlyCollection<StartupDiscoverySource> StartupSources { get; init; } = StartupManager.CreateDefaultSources();

#nullable enable
        /// <summary>The cache used by this scan, or null when caching is disabled.</summary>
        public IApplicationInfoCache? AppInfoCache { get; init; }
#nullable restore
    }
}
