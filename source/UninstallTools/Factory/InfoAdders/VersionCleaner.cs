/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

namespace UninstallTools.Factory.InfoAdders
{
    internal sealed class VersionCleaner : IMissingInfoAdder
    {
        public void AddMissingInformation(ApplicationUninstallerEntry target)
        {
            if (string.IsNullOrEmpty(target.DisplayVersion)) return;

            target.DisplayVersion = ApplicationEntryTools.CleanupDisplayVersion(target.DisplayVersion);
        }

        public InfoAdderPriority Priority => InfoAdderPriority.RunDeadLast;

        public bool CanRun(ApplicationUninstallerEntry entry) =>
            !string.IsNullOrEmpty(entry.DisplayVersion);
    }
}
