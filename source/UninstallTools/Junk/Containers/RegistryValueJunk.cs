/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System.IO;
using Klocman.Tools;

#nullable enable annotations
namespace UninstallTools.Junk.Containers
{
    public class RegistryValueJunk : RegistryKeyJunk
    {
        public RegistryValueJunk(string containingKeyPath, string valueName, ApplicationUninstallerEntry application,
            IJunkSource? source) : base(containingKeyPath, application, source)
        {
            ValueName = valueName;
        }

        public string ValueName { get; }




        public string? DisplayValueName { get; set; }

        public override void Backup(string backupDirectory)
        {
            var dir = CreateBackupDirectory(backupDirectory);
            var name = PathTools.SanitizeFileName(FullRegKeyPath + " - " + ValueName) + ".reg";
            RegistryBackup.ExportValue(Path.Combine(dir, name), FullRegKeyPath, ValueName);
        }

        public override string GetDisplayName()
        {
            return base.GetDisplayName() + " => " + (DisplayValueName ?? ValueName);
        }

        internal override void Delete()
        {
            using (var key = RegistryTools.OpenRegistryKey(FullRegKeyPath, true))
            {
                if (key == null) throw new IOException($"Registry key is no longer available: {FullRegKeyPath}");
                key.DeleteValue(ValueName);
            }
        }
    }
}