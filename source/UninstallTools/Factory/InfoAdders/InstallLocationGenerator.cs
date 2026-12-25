/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

namespace UninstallTools.Factory.InfoAdders
{
    internal sealed class InstallLocationGenerator : IMissingInfoAdder
    {
        public void AddMissingInformation(ApplicationUninstallerEntry target)
        {
            if (target.UninstallerKind == UninstallerType.Nsis || target.UninstallerKind == UninstallerType.InnoSetup)
            {
                if(!string.IsNullOrEmpty(target.UninstallerLocation))
                    target.InferInstallLocation(target.UninstallerLocation);
            }
        }

        public InfoAdderPriority Priority => InfoAdderPriority.RunFirst;

        public bool CanRun(ApplicationUninstallerEntry entry) =>
            entry.UninstallerKind is UninstallerType.Nsis or UninstallerType.InnoSetup &&
            string.IsNullOrEmpty(entry.InstallLocation) && !string.IsNullOrEmpty(entry.UninstallerLocation);
    }
}
