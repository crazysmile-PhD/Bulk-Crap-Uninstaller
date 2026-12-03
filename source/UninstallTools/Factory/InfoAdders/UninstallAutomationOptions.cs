/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

namespace UninstallTools.Factory.InfoAdders
{
    /// <summary>Automation choices and helper availability for one enrichment operation.</summary>
    public sealed class UninstallAutomationOptions
    {
        public bool Enabled { get; init; }
        public bool KillStuck { get; init; }
        public bool HelperExists { get; init; }
        public string HelperPath { get; init; } = string.Empty;
    }
}
