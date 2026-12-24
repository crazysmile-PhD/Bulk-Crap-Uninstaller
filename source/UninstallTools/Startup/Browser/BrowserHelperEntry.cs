/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections;
using System.IO;
using Microsoft.Win32;
using System.Linq;
using Klocman.Tools;
using UninstallTools.Properties;

namespace UninstallTools.Startup.Browser
{
    public sealed class BrowserHelperEntry : StartupEntryBase
    {
        private bool _disabled;

        public BrowserHelperEntry(string programName, string command, string parentKeyPath,
            string className, bool disabled, bool isWow)
        {
            ProgramName = programName;
            Command = command;

            ParentLongName = parentKeyPath;
            EntryLongName = className;
            _disabled = disabled;
            IsWow = isWow;
            
            CommandFilePath = ProcessCommandString(Command);

            if(CommandFilePath != null)
                FillInformationFromFile(CommandFilePath);
        }

        private bool IsWow { get; }

        public override bool Disabled
        {
            get { return _disabled; }
            set
            {
                if (_disabled == value) return;

                MoveRegistration();

                _disabled = value;
            }
        }

        private void MoveRegistration()
        {
            if (!BrowserEntryFactory.Matches(this)) throw new IOException($"The browser registration changed: {EntryLongName}");
            using var from = RegistryTools.OpenRegistryKey(GetRealParentPath(), true) ?? throw new IOException(EntryLongName);
            using var source = from.OpenSubKey(EntryLongName) ?? throw new IOException(EntryLongName);
            using var to = RegistryTools.CreateSubKeyRecursively(GetRealParentPath(true));
            if (source.SubKeyCount != 0 || to.GetSubKeyNames().Contains(EntryLongName, StringComparer.OrdinalIgnoreCase))
                throw new IOException($"Cannot move a shared or conflicting browser registration: {EntryLongName}");

            var names = source.GetValueNames();
            using var target = to.CreateSubKey(EntryLongName);
            if (target.ValueCount != 0 || target.SubKeyCount != 0) throw new IOException(EntryLongName);
            foreach (var name in names)
            {
                var value = source.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) ?? throw new IOException(name);
                target.SetValue(name, value, source.GetValueKind(name));
            }
            if (source.ValueCount != names.Length || target.ValueCount != names.Length ||
                !names.All(name => source.GetValueKind(name) == target.GetValueKind(name) &&
                    StructuralComparisons.StructuralEqualityComparer.Equals(
                        source.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames),
                        target.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames))))
                throw new IOException($"The browser registration changed: {EntryLongName}");
            from.DeleteSubKey(EntryLongName);
        }

        public override string ParentShortName
        {
            get { return Localisation.Startup_Shortname_BrowserHelper + (IsWow ? " (Wow)" : string.Empty); }
            protected set { }
        }

        public string GetRealParentPath(bool opposite = false)
        {
            return (opposite ? !_disabled : _disabled)
                ? Path.Combine(ParentLongName, BrowserEntryFactory.AutorunsDisabledKeyName)
                : ParentLongName;
        }

        internal override void DeleteCore()
        {
            if (!BrowserEntryFactory.Matches(this)) throw new IOException($"The browser registration changed: {EntryLongName}");
            using var key = RegistryTools.OpenRegistryKey(GetRealParentPath(), true);
            if (key == null) throw new IOException($"The browser registration is missing: {EntryLongName}");
            key.DeleteSubKey(EntryLongName);
        }

        public override bool StillExists()
        {
            using (var key = RegistryTools.OpenRegistryKey(GetRealParentPath()))
                return BrowserEntryFactory.Matches(this) && key != null && key.GetSubKeyNames().Contains(EntryLongName, StringComparer.OrdinalIgnoreCase);
        }

        public override void CreateBackup(string backupPath)
        {
            var name = PathTools.SanitizeFileName(Localisation.Startup_Shortname_BrowserHelper + " - " + ProgramName);
            RegistryBackup.Export(Path.Combine(backupPath, name + ".reg"), [Path.Combine(GetRealParentPath(), EntryLongName)]);
        }
    }
}
