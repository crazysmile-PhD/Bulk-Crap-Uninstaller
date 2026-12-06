/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.IO;
using Klocman.Tools;
using Microsoft.VisualBasic.FileIO;

namespace UninstallTools.Junk.Containers
{
    public class FileSystemJunk : JunkResultBase
    {
        public FileSystemJunk(FileSystemInfo path, ApplicationUninstallerEntry application, IJunkSource source) : base(application, source)
        {
            Path = path;
        }

        public FileSystemInfo Path { get; }

        public override void Backup(string backupDirectory)
        {

        }

        public override void Delete()
        {
            // VisualBasic FileIO falls back to permanent deletion when there is no
            // interactive desktop, even when SendToRecycleBin was requested.
            if (!Environment.UserInteractive)
                throw new InvalidOperationException("An interactive Windows session is required to recycle files.");
            if (Path is DirectoryInfo)
                FileSystem.DeleteDirectory(Path.FullName, UIOption.AllDialogs,
                    RecycleOption.SendToRecycleBin, UICancelOption.ThrowException);
            else if (Path is FileInfo)
                FileSystem.DeleteFile(Path.FullName, UIOption.AllDialogs,
                    RecycleOption.SendToRecycleBin, UICancelOption.ThrowException);
            else
                throw new NotSupportedException("Unknown FileSystemInfo implementation");
        }

        public override string GetDisplayName()
        {
            return Path.FullName;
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
