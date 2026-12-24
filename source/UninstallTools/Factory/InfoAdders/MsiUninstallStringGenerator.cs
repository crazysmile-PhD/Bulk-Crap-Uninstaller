/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using UninstallTools.Uninstaller;

namespace UninstallTools.Factory.InfoAdders
{
    internal sealed class MsiUninstallStringGenerator : IMissingInfoAdder
    {
        public void AddMissingInformation(ApplicationUninstallerEntry target)
        {
            if (target.UninstallerKind != UninstallerType.Msiexec)
                return;

            if (string.IsNullOrEmpty(target.UninstallString))
                target.UninstallString = UninstallManager.GetMsiString(target.BundleProviderKey,
                    MsiUninstallModes.Uninstall);

            if (string.IsNullOrEmpty(target.QuietUninstallString))
                target.QuietUninstallString = UninstallManager.GetMsiString(target.BundleProviderKey,
                    MsiUninstallModes.QuietUninstall);
        }

        public InfoAdderPriority Priority => InfoAdderPriority.Normal;

        public bool CanRun(ApplicationUninstallerEntry entry) =>
            entry.UninstallerKind == UninstallerType.Msiexec && entry.BundleProviderKey != default &&
            (!entry.UninstallPossible || string.IsNullOrEmpty(entry.QuietUninstallString));
    }
}
