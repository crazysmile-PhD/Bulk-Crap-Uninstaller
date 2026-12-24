/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using System;
using System.Diagnostics;
using Klocman;
using System.IO;
using Klocman.Tools;

namespace UninstallTools.Startup
{
    public abstract class StartupEntryBase
    {

        public virtual string Command { get; protected set; } = string.Empty;

        public virtual string? CommandFilePath { get; protected set; }

        public virtual string? Company { get; protected set; }

        public abstract bool Disabled { get; set; }

        public virtual string ProgramName { get; protected set; } = string.Empty;

        public virtual string? ProgramNameTrimmed { get; protected set; }

        public virtual string ParentShortName { get; protected set; } = string.Empty;

        public virtual string ParentLongName { get; protected set; } = string.Empty;

        public virtual string EntryLongName { get; protected set; } = string.Empty;

        public virtual string? FullLongName => ParentLongName != null && EntryLongName != null
            ? PathTools.GenerousCombine(ParentLongName, EntryLongName)
            : null;

        // Both the startup manager and leftover cleanup enter here. Each provider
        // must compare its live registration with the snapshot before modifying it.
        public void Delete()
        {
            if (!CanRemove(RemovalLocations.Default))
                throw new IOException($"Cannot verify the startup command for {ProgramName}.");
            DeleteCore();
        }

        internal bool CanRemove(RemovalLocations locations) =>
            !string.IsNullOrWhiteSpace(CommandFilePath) && locations.Allows(CommandFilePath, directory: false);

        internal abstract void DeleteCore();

        public abstract bool StillExists();

        public virtual string ToLongString()
        {
            return $"{ProgramName} | {Company} | {Command}";
        }

        public abstract void CreateBackup(string backupPath);

        public override string ToString()
        {
            return FullLongName ?? ProgramName;
        }

        protected static string? ProcessCommandString(string? command)
        {
            if (string.IsNullOrEmpty(command))
                return null;

            return ProcessStartCommand.TryParse(command, out var temp) ? temp.FileName : null;
        }

        protected void FillInformationFromFile(string? commandFilename)
        {
            if (!File.Exists(commandFilename))
                return;

            try
            {
                var info = FileVersionInfo.GetVersionInfo(commandFilename);
                Company = info.CompanyName;

                var fileDesc = StringTools.StripStringFromVersionNumber(info.FileDescription);
                if (!string.IsNullOrEmpty(fileDesc))
                    ProgramNameTrimmed = fileDesc;
                else
                    ProgramNameTrimmed = !string.IsNullOrEmpty(info.ProductName)
                        ? info.ProductName
                        : StringTools.StripStringFromVersionNumber(ProgramName);
            }
            catch
            {

            }
        }
    }
}