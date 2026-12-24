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

        // Display ties in the inventory but do not change a shared startup through one app.
        internal string? ExclusiveDirectory { get; set; }

        internal bool BelongsTo(ApplicationUninstallerEntry app) =>
            ExclusiveDirectory is { } directory &&
            (string.Equals(directory, PathTools.NormalizeFilesystemPathForComparison(app.InstallLocation), StringComparison.OrdinalIgnoreCase) ||
             string.Equals(directory, PathTools.NormalizeFilesystemPathForComparison(app.UninstallerLocation), StringComparison.OrdinalIgnoreCase)) &&
            PathTools.ContainsNormalizedPath(directory, PathTools.NormalizeFilesystemPathForComparison(CommandFilePath), false);

        public virtual string? Company { get; protected set; }

        public abstract bool Disabled { get; set; }

        public virtual string ProgramName { get; protected set; } = string.Empty;

        public virtual string? ProgramNameTrimmed { get; protected set; }

        public virtual string ParentShortName { get; protected set; } = string.Empty;

        public virtual string ParentLongName { get; protected set; } = string.Empty;

        public virtual string EntryLongName { get; protected set; } = string.Empty;

        public virtual string? FullLongName => ParentLongName != null && EntryLongName != null
            ? Path.Combine(ParentLongName, EntryLongName)
            : null;

        // Both the startup manager and leftover cleanup enter here. Each provider
        // must compare its live registration with the snapshot before modifying it.
        public void Delete()
        {
            if (!CanModify)
                throw new IOException($"Cannot verify the startup command for {ProgramName}.");
            DeleteCore();
        }

        internal bool CanModify => CanRemove(RemovalLocations.Default);

        internal virtual bool CanRemove(RemovalLocations locations) =>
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
            if (!WindowsCommands.IsDrivePath(commandFilename) || !File.Exists(commandFilename))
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
            catch (Exception ex) when (ExternalFailure.Deployment(ex))
            {
                Trace.WriteLine(ex);
            }
        }
    }
}