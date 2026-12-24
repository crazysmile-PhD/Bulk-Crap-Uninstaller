/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Diagnostics;
using System.IO;
using Klocman.Tools;

namespace UninstallTools.Junk.Containers
{
    public class RunProcessJunk : JunkResultBase
    {
        public ProcessStartCommand ProcessToStart { get; }

        private readonly string _junkName;

        public RunProcessJunk(ApplicationUninstallerEntry application, IJunkSource source, ProcessStartCommand processToStart, string junkName) : base(application, source)
        {
            _junkName = junkName;
            ProcessToStart = processToStart;
        }

        public override void Backup(string backupDirectory)
        {

        }

        internal override void Delete()
        {
            var info = ProcessToStart.ToProcessStartInfo();
            info.WindowStyle = ProcessWindowStyle.Minimized;
            info.UseShellExecute = true;
            using var process = Process.Start(info) ?? throw new IOException($"Could not start {info.FileName}.");
            process.WaitForExit();
            CheckExitCode(process.ExitCode);
        }

        internal static void CheckExitCode(int exitCode)
        {
            // Chocolatey can report a successful operation with a pending or initiated reboot.
            if (exitCode is not (0 or 1641 or 3010))
                throw new IOException($"Cleanup command exited with code 0x{exitCode:X8}.");
        }

        public override string GetDisplayName()
        {
            return $"{_junkName} ({ProcessToStart})";
        }

        public override void Open()
        {
            WindowsTools.OpenExplorerFocusedOnObject(ProcessToStart.FileName);
        }
    }
}