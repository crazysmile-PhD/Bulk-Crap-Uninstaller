/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.IO;
using Klocman;

namespace UninstallTools.Factory.InfoAdders
{
    internal sealed class SimpleDeleteUninstallStringGenerator : IMissingInfoAdder
    {
        public void AddMissingInformation(ApplicationUninstallerEntry target)
        {
            ArgumentNullException.ThrowIfNull(target);
            if (target.UninstallerKind != UninstallerType.SimpleDelete || target.IsProtected ||
                !FolderRemoval.IsCandidate(target.ConfirmedInstallLocation)) return;

            var helper = Path.Combine(UninstallToolsGlobalConfig.AssemblyLocation, FolderRemoval.Executable);
            if (!File.Exists(helper)) return;
            var folder = Path.TrimEndingDirectorySeparator(target.ConfirmedInstallLocation);
            target.UninstallString = $"\"{helper}\" \"{folder}\"";
            target.QuietUninstallString = $"\"{helper}\" /Q \"{folder}\"";
        }

        public InfoAdderPriority Priority => InfoAdderPriority.RunDeadLast;

        public bool CanRun(ApplicationUninstallerEntry entry) =>
            entry.UninstallerKind == UninstallerType.SimpleDelete && !entry.IsProtected &&
            !string.IsNullOrEmpty(entry.ConfirmedInstallLocation) && !entry.UninstallPossible && !entry.QuietUninstallPossible;
    }
}
