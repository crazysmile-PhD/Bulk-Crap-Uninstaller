namespace UninstallTools.Uninstaller
{
    /// <summary>Daemon settings and helper availability for one uninstall task.</summary>
    public sealed class AutomationDaemonOptions
    {
        public bool Enabled { get; init; }
        public bool HelperExists { get; init; }
        public string HelperPath { get; init; } = string.Empty;
    }
}
