/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

namespace UninstallTools.Factory.InfoAdders
{

    public sealed class UninstallAutomationOptions
    {
        public bool Enabled { get; init; }
        public bool KillStuck { get; init; }
        public bool HelperExists { get; init; }
        public string HelperPath { get; init; } = string.Empty;
    }
}
