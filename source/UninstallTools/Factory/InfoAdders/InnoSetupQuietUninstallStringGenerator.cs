/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

namespace UninstallTools.Factory.InfoAdders
{
    public class InnoSetupQuietUninstallStringGenerator : IMissingInfoAdder
    {
        private readonly bool _automationEnabled;

        public InnoSetupQuietUninstallStringGenerator(bool automationEnabled) => _automationEnabled = automationEnabled;

        public void AddMissingInformation(ApplicationUninstallerEntry target)
        {
            if (target.UninstallerKind != UninstallerType.InnoSetup || string.IsNullOrEmpty(target.UninstallerFullFilename))
                return;

            if (!_automationEnabled)
                return;








            target.QuietUninstallString = $"\"{target.UninstallerFullFilename}\" /VERYSILENT /SUPPRESSMSGBOXES /NORESTART";
        }

        public string[] RequiredValueNames { get; } = {
            nameof(ApplicationUninstallerEntry.UninstallerFullFilename),
            nameof(ApplicationUninstallerEntry.UninstallerKind)
        };

        public bool RequiresAllValues { get; } = true;
        public bool AlwaysRun { get; } = true;

        public string[] CanProduceValueNames { get; } = {
            nameof(ApplicationUninstallerEntry.QuietUninstallString)
        };

        public InfoAdderPriority Priority { get; } = InfoAdderPriority.Normal;
    }
}