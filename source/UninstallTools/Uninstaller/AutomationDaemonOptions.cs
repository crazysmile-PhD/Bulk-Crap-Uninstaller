namespace UninstallTools.Uninstaller
{

    public sealed class AutomationDaemonOptions
    {
        public bool Enabled { get; init; }
        public bool HelperExists { get; init; }
        public string HelperPath { get; init; } = string.Empty;
    }
}
