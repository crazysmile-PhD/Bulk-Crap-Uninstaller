/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.IO;
using Klocman;

namespace UninstallTools.Factory.InfoAdders
{
    public sealed class SimpleDeleteUninstallStringGenerator : IMissingInfoAdder
    {
        public void AddMissingInformation(ApplicationUninstallerEntry target)
        {
            ArgumentNullException.ThrowIfNull(target);
            if (target.UninstallerKind != UninstallerType.SimpleDelete || target.IsProtected ||
                !FolderRemoval.IsCandidate(target.InstallLocation)) return;

            var helper = Path.Combine(UninstallToolsGlobalConfig.AssemblyLocation, FolderRemoval.Executable);
            if (!File.Exists(helper)) return;
            var folder = Path.TrimEndingDirectorySeparator(target.InstallLocation);
            target.UninstallString = $"\"{helper}\" \"{folder}\"";
            target.QuietUninstallString = $"\"{helper}\" /Q \"{folder}\"";
        }

        public string[] RequiredValueNames { get; } = {
            nameof(ApplicationUninstallerEntry.UninstallerKind),
            nameof(ApplicationUninstallerEntry.InstallLocation)
        };

        public bool RequiresAllValues { get; } = true;
        public bool AlwaysRun { get; } = false;

        public string[] CanProduceValueNames { get; } = {
            nameof(ApplicationUninstallerEntry.UninstallString),
            nameof(ApplicationUninstallerEntry.QuietUninstallString)
        };

        public InfoAdderPriority Priority { get; } = InfoAdderPriority.RunDeadLast;
    }
}
