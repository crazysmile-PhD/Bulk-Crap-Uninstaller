/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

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
    }
}
