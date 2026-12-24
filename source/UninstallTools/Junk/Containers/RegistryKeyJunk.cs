/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.IO;
using Klocman.Tools;
using Microsoft.Win32;

#nullable enable annotations
namespace UninstallTools.Junk.Containers
{
    public class RegistryKeyJunk : JunkResultBase
    {
        public string FullRegKeyPath { get; }

        public RegistryKey OpenRegKey(bool writable = false)
        {
            return RegistryTools.OpenRegistryKey(FullRegKeyPath, writable);
        }

        public string RegKeyParentPath => ParentOf(FullRegKeyPath) ??
            throw new InvalidOperationException("A registry hive has no parent key.");
        public string RegKeyName => FullRegKeyPath[(FullRegKeyPath.LastIndexOf('\\', StringComparison.Ordinal) + 1)..];

        // Forward slashes and trailing spaces are legal parts of a registry key name.
        internal static string? ParentOf(string path)
        {
            var index = path.LastIndexOf('\\', StringComparison.Ordinal);
            return index > 0 ? path[..index] : null;
        }

        internal static string CanonicalPath(string path)
        {
            var root = RegistryTools.GetKeyRoot(path, false);
            var child = string.Join('\\', RegistryTools.StripKeyRoot(path).Split('\\', StringSplitOptions.RemoveEmptyEntries));
            return child.Length == 0 ? root : root + "\\" + child;
        }

        public bool RegKeyExists()
        {
            using (var key = OpenRegKey())
                return key != null;
        }

        public RegistryKeyJunk(string fullRegKeyPath, ApplicationUninstallerEntry application, IJunkSource? source) : base(application, source)
        {
            if (string.IsNullOrEmpty(fullRegKeyPath))
                throw new ArgumentException(@"Argument is null or empty", nameof(fullRegKeyPath));

            FullRegKeyPath = CanonicalPath(fullRegKeyPath);
        }

        public override void Backup(string backupDirectory)
        {
            var fileName = PathTools.SanitizeFileName(FullRegKeyPath.TrimStart('\\')) + ".reg";
            var path = Path.Combine(CreateBackupDirectory(backupDirectory), fileName);
            RegistryTools.ExportRegistry(path, new[] { FullRegKeyPath });
        }

        internal override void Delete()
        {
            using (var key = RegistryTools.OpenRegistryKey(RegKeyParentPath, true))
            {
                if (key == null) throw new IOException($"Registry key is no longer available: {RegKeyParentPath}");
                key.DeleteSubKeyTree(RegKeyName);
            }
        }

        public override void Open()
        {
            if (!RegKeyExists())
                throw new IOException($"Key \"{FullRegKeyPath}\" doesn't exist or can't be accessed");

            RegistryTools.OpenRegKeyInRegedit(FullRegKeyPath);
        }

        public override string GetDisplayName()
        {
            return FullRegKeyPath;
        }
    }
}