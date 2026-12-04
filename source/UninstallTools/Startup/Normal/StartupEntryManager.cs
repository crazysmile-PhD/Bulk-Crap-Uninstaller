/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.IO;
using System.Linq;
using System.Text;
using Klocman.Tools;
using Microsoft.Win32;

namespace UninstallTools.Startup.Normal
{
    public static class StartupEntryManager
    {
        private static IStartupDisable _disableFunctions;


        internal static IStartupDisable DisableFunctions => _disableFunctions ??= Environment.OSVersion.Version < WindowsTools.Windows8
                                                                                  ? new OldStartupDisable()
                                                                                  : new NewStartupDisable();








        public static void Delete(StartupEntry startupEntry)
        {
            if (startupEntry.Disabled)
                DisableFunctions.Enable(startupEntry);

            if (startupEntry.IsRegKey)
                RegistryTools.RemoveRegistryValue(startupEntry.ParentLongName, startupEntry.EntryLongName);
            else
                File.Delete(startupEntry.FullLongName);
        }

        public static void MoveToRegistry(StartupEntry startupEntry)
        {
            if (startupEntry.IsRegKey)
                return;


            var wasDisabled = startupEntry.Disabled;
            if (wasDisabled)
                Enable(startupEntry);


            startupEntry.Delete();


            startupEntry.IsRegKey = true;

            var newPoint =
                StartupEntryFactory.RunLocations.First(x => x.IsRegKey && (x.AllUsers == startupEntry.AllUsers)
                                                            && !x.IsRunOnce && !x.IsWow);

            startupEntry.SetParentLongName(newPoint.Path);
            startupEntry.SetParentFancyName(newPoint.Name);


            CreateRegValue(startupEntry);


            if (wasDisabled)
                Disable(startupEntry);
        }





        public static void Disable(StartupEntry startupEntry)
        {
            if (startupEntry.DisabledStore)
                return;

            DisableFunctions.Disable(startupEntry);
        }





        public static void Enable(StartupEntry startupEntry)
        {
            if (!startupEntry.DisabledStore)
                return;

            DisableFunctions.Enable(startupEntry);
        }




        public static void SetAllUsers(StartupEntry startupEntry, bool allUsers)
        {

            var target = StartupEntryFactory.RunLocations.First(x => (x.IsRegKey == startupEntry.IsRegKey)
                                                                     && (x.IsRunOnce == startupEntry.IsRunOnce) &&
                                                                     (x.AllUsers == allUsers) && !x.IsWow);


            var wasDisabled = startupEntry.Disabled;
            if (wasDisabled)
                Enable(startupEntry);


            if (startupEntry.IsRegKey)
            {
                try
                {

                    startupEntry.Delete();
                }
                catch
                {

                }
            }
            else
            {
                if (File.Exists(startupEntry.FullLongName))
                {
                    var newPath = Path.Combine(target.Path, startupEntry.EntryLongName);
                    File.Delete(newPath);
                    File.Move(startupEntry.FullLongName, newPath);
                }
            }


            startupEntry.SetParentLongName(target.Path);
            startupEntry.AllUsersStore = allUsers;


            if (startupEntry.IsRegKey)
                CreateRegValue(startupEntry);


            if (wasDisabled)
                Disable(startupEntry);
        }





        internal static void CreateRegValue(StartupEntry startupEntry)
        {
            if (string.IsNullOrEmpty(startupEntry.Command))
                return;

            using (var runKey = RegistryTools.CreateSubKeyRecursively(startupEntry.ParentLongName))
            {
                runKey.SetValue(startupEntry.EntryLongName, startupEntry.Command, RegistryValueKind.String);
            }
        }




        public static void CreateBackup(StartupEntry startupEntry, string backupPath)
        {
            var newPath = Path.Combine(backupPath, "Startup - " + startupEntry.EntryLongName);
            if (startupEntry.IsRegKey)
            {
                var sb = new StringBuilder();
                sb.AppendLine("Windows Registry Editor Version 5.00");
                sb.AppendLine();
                sb.AppendLine($@"[{startupEntry.ParentLongName}]");
                sb.AppendLine(
                    $"\"{startupEntry.EntryLongName}\"=\"{startupEntry.Command.Replace("\\", "\\\\").Replace("\"", "\\\"")}\"");
                File.WriteAllText(newPath + ".reg", sb.ToString());
            }
            else
            {
                if (!File.Exists(newPath))
                    File.Delete(newPath);

                if (startupEntry.Disabled)
                {
                    var disabledFile = DisableFunctions.GetDisabledEntryPath(startupEntry);
                    if (File.Exists(disabledFile))
                        File.Copy(disabledFile, newPath);
                }
                else
                {
                    if (File.Exists(startupEntry.FullLongName))
                        File.Copy(startupEntry.FullLongName, newPath);
                }
            }
        }
    }
}