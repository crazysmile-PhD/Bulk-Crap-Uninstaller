/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using Klocman.Extensions;

namespace UninstallTools.Factory.InfoAdders
{
    public class NsisQuietUninstallStringGenerator : IMissingInfoAdder
    {
        private readonly bool _automationEnabled;
        private readonly bool _killStuck;
        private readonly bool _helperExists;
        private readonly string _helperPath;

        public NsisQuietUninstallStringGenerator(bool automationEnabled, bool killStuck, bool helperExists, string helperPath)
        {
            _automationEnabled = automationEnabled;
            _killStuck = killStuck;
            _helperExists = helperExists;
            _helperPath = helperPath ?? throw new System.ArgumentNullException(nameof(helperPath));
        }

        public void AddMissingInformation(ApplicationUninstallerEntry target)
        {
            if (target.QuietUninstallPossible || target.UninstallerKind != UninstallerType.Nsis ||
                string.IsNullOrEmpty(target.UninstallString))
                return;

            if (!_automationEnabled || !_helperExists)
                return;

            var nsisCommandStart = $"\"{_helperPath}\" {nameof(UninstallerType.Nsis)} ";

            nsisCommandStart = nsisCommandStart.AppendIf(_killStuck, "/K ");

            target.QuietUninstallString = nsisCommandStart.Append(target.UninstallString);
        }

        public string[] RequiredValueNames { get; } = {
            nameof(ApplicationUninstallerEntry.UninstallString),
            nameof(ApplicationUninstallerEntry.UninstallerKind)
        };

        public bool RequiresAllValues { get; } = true;
        public bool AlwaysRun { get; } = false;

        public string[] CanProduceValueNames { get; } = {
            nameof(ApplicationUninstallerEntry.QuietUninstallString)
        };

        public InfoAdderPriority Priority { get; } = InfoAdderPriority.Normal;
    }
}