/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.IO;
using Klocman;
using Klocman.Tools;
using Microsoft.VisualBasic.FileIO;

#nullable enable annotations
namespace UninstallTools.Junk.Containers
{
    public class FileSystemJunk : JunkResultBase
    {
        public FileSystemJunk(FileSystemInfo path, ApplicationUninstallerEntry? application, IJunkSource? source) : base(application, source)
        {
            Path = path ?? throw new ArgumentNullException(nameof(path));
            _reviewedPath = path.FullName;
            CanReview = path is not DirectoryInfo { Parent: null } && !FileSystemGuard.HasLink(_reviewedPath);
            if (CanReview)
                _identity = FileSystemGuard.ReadIdentity(_reviewedPath, path is DirectoryInfo);
        }

        private readonly string _reviewedPath;
        private readonly FileSystemGuard.Identity? _identity;
        internal bool CanReview { get; }
        internal string ReviewedPath => _reviewedPath;
        public FileSystemInfo Path { get; }

        public static bool Covers(FileSystemJunk parent, FileSystemJunk item)
        {
            ArgumentNullException.ThrowIfNull(parent);
            ArgumentNullException.ThrowIfNull(item);
            if (parent.Path is DirectoryInfo)
                return PathTools.IsFilesystemPathInsideBasePath(parent._reviewedPath, item._reviewedPath,
                    item.Path is DirectoryInfo);
            return item.Path is FileInfo && string.Equals(parent._reviewedPath, item._reviewedPath,
                StringComparison.OrdinalIgnoreCase);
        }

        public void ValidateForRemoval()
        {
            if (!CanReview || _identity == null || !RemovalLocations.Default.Allows(_reviewedPath, Path is DirectoryInfo) ||
                !string.Equals(_reviewedPath, Path.FullName, StringComparison.Ordinal) ||
                FileSystemGuard.HasLink(_reviewedPath) ||
                !FileSystemGuard.IsCanonicalPath(System.IO.Path.TrimEndingDirectorySeparator(_reviewedPath)) ||
                FileSystemGuard.ReadIdentity(_reviewedPath, Path is DirectoryInfo) != _identity)
                throw new IOException($"Cleanup target changed or cannot be verified: {_reviewedPath}");
        }

        public override void Backup(string backupDirectory)
        {

        }

        internal override void Delete()
        {
            // VisualBasic FileIO falls back to permanent deletion when there is no
            // interactive desktop, even when SendToRecycleBin was requested.
            if (!Environment.UserInteractive)
                throw new InvalidOperationException("An interactive Windows session is required to recycle files.");
            if (Path is DirectoryInfo)
                FileSystem.DeleteDirectory(_reviewedPath, UIOption.AllDialogs,
                    RecycleOption.SendToRecycleBin, UICancelOption.ThrowException);
            else if (Path is FileInfo)
                FileSystem.DeleteFile(_reviewedPath, UIOption.AllDialogs,
                    RecycleOption.SendToRecycleBin, UICancelOption.ThrowException);
            else
                throw new NotSupportedException("Unknown FileSystemInfo implementation");
        }

        public override string GetDisplayName()
        {
            return _reviewedPath;
        }

        public override void Open()
        {
            if (Path.Exists)
                WindowsTools.OpenExplorerFocusedOnObject(Path.FullName);
            else
                throw new FileNotFoundException(null, Path.FullName);
        }
    }
}
