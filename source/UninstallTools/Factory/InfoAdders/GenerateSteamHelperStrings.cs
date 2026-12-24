/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Linq;

namespace UninstallTools.Factory.InfoAdders
{
    public class GenerateSteamHelperStrings : IMissingInfoAdder
    {
        public GenerateSteamHelperStrings(bool automationEnabled) { }

        public void AddMissingInformation(ApplicationUninstallerEntry target)
        {
            if (target.UninstallerKind != UninstallerType.Steam) return;
            
            var appId = (target.RatingId ?? string.Empty).Split(new[] { " " }, StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
            if (!int.TryParse(appId, out var parsed) || parsed <= 0) return;

            target.UninstallString = $"\"{DiscoveryHelper.Steam.ExecutablePath}\" uninstall {appId}";
            target.QuietUninstallString = null;
        }

        public string[] RequiredValueNames { get; } = {
            nameof(ApplicationUninstallerEntry.UninstallerKind),
            nameof(ApplicationUninstallerEntry.RatingId)
        };
        public bool RequiresAllValues { get; } = true;
        public bool AlwaysRun { get; } = true;

        public string[] CanProduceValueNames { get; } = {
            nameof(ApplicationUninstallerEntry.UninstallString),
            nameof(ApplicationUninstallerEntry.QuietUninstallString)
        };
        public InfoAdderPriority Priority { get; } = InfoAdderPriority.RunLast;
    }
}