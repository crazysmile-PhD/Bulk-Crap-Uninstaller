/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Linq;

namespace UninstallTools.Factory.InfoAdders
{
    internal sealed class GenerateSteamHelperStrings : IMissingInfoAdder
    {

        public void AddMissingInformation(ApplicationUninstallerEntry target)
        {
            if (target.UninstallerKind != UninstallerType.Steam) return;
            
            var appId = (target.RatingId ?? string.Empty).Split(new[] { " " }, StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
            if (!int.TryParse(appId, out var parsed) || parsed <= 0) return;

            target.UninstallString = $"\"{DiscoveryHelper.Steam.ExecutablePath}\" uninstall {appId}";
            target.QuietUninstallString = null;
        }

        public InfoAdderPriority Priority => InfoAdderPriority.RunLast;

        public bool CanRun(ApplicationUninstallerEntry entry) =>
            entry.UninstallerKind == UninstallerType.Steam && !string.IsNullOrEmpty(entry.RatingId);
    }
}
