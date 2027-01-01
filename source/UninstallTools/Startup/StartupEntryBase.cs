#nullable enable
using System;
using Klocman;
using System.IO;
using Klocman.Tools;

namespace UninstallTools.Startup
{
    public abstract class StartupEntryBase
    {

        public virtual string Command { get; protected set; } = string.Empty;

        public virtual string? CommandFilePath { get; protected set; }

        internal string? ExclusiveDirectory { get; set; }

        internal bool BelongsTo(ApplicationUninstallerEntry app) =>
            ExclusiveDirectory is { } directory &&
            string.Equals(directory, PathTools.NormalizeFilesystemPathForComparison(app.ConfirmedInstallLocation), StringComparison.OrdinalIgnoreCase) &&
            PathTools.ContainsNormalizedPath(directory, PathTools.NormalizeFilesystemPathForComparison(CommandFilePath), false);

        public abstract bool Disabled { get; set; }

        internal virtual bool StartsAutomatically => !Disabled;

        // Captured by the batch history before the action runs. Use immutable, value-equal
        // snapshots so a fresh scan of the same entry is recognized across instances.
        internal virtual object? ReviewVersion => null;

        public virtual string ProgramName { get; protected set; } = string.Empty;

        public virtual string ParentShortName { get; protected set; } = string.Empty;

        public virtual string ParentLongName { get; protected set; } = string.Empty;

        public virtual string EntryLongName { get; protected set; } = string.Empty;

        public virtual string? FullLongName => ParentLongName != null && EntryLongName != null
            ? Path.Combine(ParentLongName, EntryLongName)
            : null;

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
    }
}
