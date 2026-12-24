/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.IO;

namespace UninstallTools.Factory.InfoAdders
{
    internal sealed class InstallDateAdder : IMissingInfoAdder
    {
        public void AddMissingInformation(ApplicationUninstallerEntry target)
        {
            try
            {
                if (File.Exists(target.UninstallerFullFilename))
                    target.InstallDate = File.GetCreationTime(target.UninstallerFullFilename);
                else if (Directory.Exists(target.InstallLocation))
                    target.InstallDate = Directory.GetLastWriteTime(target.InstallLocation);
            }
            catch
            {
                target.InstallDate = DateTime.MinValue;
            }
        }

        public InfoAdderPriority Priority => InfoAdderPriority.RunLast;

        public bool CanRun(ApplicationUninstallerEntry entry) =>
            entry.InstallDate == default &&
            (!string.IsNullOrEmpty(entry.InstallLocation) || !string.IsNullOrEmpty(entry.UninstallerFullFilename));
    }
}
