/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

namespace UninstallTools.Factory.InfoAdders
{
    internal sealed class GenerateSteamHelperStrings : IMissingInfoAdder
    {

        public void AddMissingInformation(ApplicationUninstallerEntry target)
        {
            if (target.UninstallerKind != UninstallerType.Steam) return;
            target.QuietUninstallString = null;
            target.UninstallString = SteamFactory.TryGetAppId(target.RatingId, out var id)
                ? $"\"{DiscoveryHelper.Steam.ExecutablePath}\" uninstall {id}"
                : null;
        }

        public InfoAdderPriority Priority => InfoAdderPriority.RunLast;

        public bool CanRun(ApplicationUninstallerEntry entry) => entry.UninstallerKind == UninstallerType.Steam;
    }
}
