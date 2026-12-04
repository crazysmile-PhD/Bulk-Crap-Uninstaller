/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System.IO;
using Klocman.Extensions;
using Klocman.Resources;
using Klocman.Tools;

namespace UninstallTools.Startup.Normal
{



    public sealed class StartupEntry : StartupEntryBase
    {
        internal bool AllUsersStore;
        internal bool DisabledStore;

        internal StartupEntry(StartupPointData dataPoint, string fileName, string targetString)
        {
            AllUsersStore = dataPoint.AllUsers;
            IsRegKey = dataPoint.IsRegKey;
            IsRunOnce = dataPoint.IsRunOnce;
            EntryLongName = fileName;
            ParentShortName = dataPoint.Name;
            ParentLongName = dataPoint.Path?.TrimEnd('\\');

            Command = targetString ?? string.Empty;

            if (!string.IsNullOrEmpty(EntryLongName))
                ProgramName = IsRegKey ? EntryLongName : Path.GetFileNameWithoutExtension(EntryLongName);

            if (!string.IsNullOrEmpty(targetString))
            {
                CommandFilePath = ProcessCommandString(Command);

                if (CommandFilePath != null)
                    FillInformationFromFile(CommandFilePath);

                if (string.IsNullOrEmpty(ProgramName))
                    ProgramName = ProgramNameTrimmed;
            }

            if (string.IsNullOrEmpty(ProgramName))
                ProgramName = targetString ?? dataPoint.Name ?? CommonStrings.Unknown;
            if (string.IsNullOrEmpty(ProgramNameTrimmed))
                ProgramNameTrimmed = StringTools.StripStringFromVersionNumber(ProgramName);
        }





        public override bool Disabled
        {
            get { return DisabledStore; }
            set
            {
                if (value != DisabledStore)
                {
                    if (value)
                    {
                        StartupEntryManager.Disable(this);
                    }
                    else
                    {
                        StartupEntryManager.Enable(this);
                    }

                    DisabledStore = value;
                }
            }
        }




        public bool AllUsers
        {
            get { return AllUsersStore; }
            set
            {
                if (AllUsersStore != value)
                {
                    StartupEntryManager.SetAllUsers(this, value);
                }
            }
        }




        public bool IsRegKey { get; internal set; }




        public bool IsRunOnce { get; internal set; }




        public override string EntryLongName { get; protected set; }




        internal string BackupPath { get; set; }




        public override void Delete()
        {
            StartupEntryManager.Delete(this);
        }





        public override bool StillExists()
        {
            try
            {
                if (Disabled)
                    return StartupEntryManager.DisableFunctions.StillExists(this);

                if (!IsRegKey) return File.Exists(FullLongName);

                using (var key = RegistryTools.OpenRegistryKey(ParentLongName))
                    return key != null && !string.IsNullOrEmpty(key.GetStringSafe(EntryLongName));
            }
            catch
            {
                return false;
            }
        }


        internal void SetParentFancyName(string newValue)
        {
            ParentShortName = newValue;
        }


        internal void SetParentLongName(string newValue)
        {
            ParentLongName = newValue;
        }




        public override string ToLongString()
        {
            return $"{ProgramName} | {Company} | {ParentLongName} | {Command}";
        }

        public override void CreateBackup(string backupPath)
        {
            StartupEntryManager.CreateBackup(this, backupPath);
        }
    }
}