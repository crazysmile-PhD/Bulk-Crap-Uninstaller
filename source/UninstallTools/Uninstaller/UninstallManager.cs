/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Globalization;
using System.Threading;
using Klocman;
using Klocman.Extensions;
using Klocman.Tools;
using Klocman.WindowsInstaller;
using UninstallTools.Factory;

namespace UninstallTools.Uninstaller
{
    public static class UninstallManager
    {
        private const int SimulationDelay = 2500;




        public static bool Rename(this ApplicationUninstallerEntry entry, string newName)
        {
            if (string.IsNullOrEmpty(newName) || newName.ContainsAny(StringTools.InvalidPathChars))
                return false;

            using (var key = entry.OpenRegKey(true))
            {
                key.SetValue(RegistryFactory.RegistryNameDisplayName, newName);
            }
            return true;
        }








        public static BulkUninstallTask CreateBulkUninstallTask(IReadOnlyList<BulkUninstallEntry> targets,
            BulkUninstallConfiguration configuration)
        {
            return new BulkUninstallTask(targets, configuration);
        }







        public static Process RunUninstaller(this ApplicationUninstallerEntry entry)
        {
            return RunUninstaller(entry, false, false);
        }











        public static Process RunUninstaller(this ApplicationUninstallerEntry entry, bool silentIfAvailable, bool simulate, bool safeMode = false)
        {
            if (entry == null) throw new ArgumentNullException(nameof(entry));
            try
            {
                ProcessStartInfo startInfo = null;
                string fallBack = null;

                if (entry.UninstallerKind is UninstallerType.Steam or UninstallerType.Oculus)
                {
                    // Store entries can be cached; never execute their saved command strings.
                    startInfo = CreateStoreStartInfo(entry, UninstallToolsGlobalConfig.AssemblyLocation);
                }
                else if (entry.UninstallerKind == UninstallerType.SimpleDelete)
                {
                    // Never execute an old cached del command or let the shell reparse a folder.
                    startInfo = CreateFolderStartInfo(entry, UninstallToolsGlobalConfig.AssemblyLocation,
                        silentIfAvailable && entry.QuietUninstallPossible);
                }
                else if (silentIfAvailable && entry.QuietUninstallPossible)
                {

                    try
                    {
                        startInfo = ProcessTools.SeparateArgsFromCommand(entry.QuietUninstallString).ToProcessStartInfo();
                        Debug.Assert(!startInfo.FileName.Contains(' ') || File.Exists(startInfo.FileName));
                        if (QuietUninstallerIsCLI(entry))
                        {

                            startInfo.WindowStyle = ProcessWindowStyle.Minimized;
                        }
                    }
                    catch (FormatException)
                    {
                        fallBack = entry.QuietUninstallString;
                    }
                }
                else if (entry.UninstallPossible)
                {

                    try
                    {
                        startInfo = ProcessTools.SeparateArgsFromCommand(entry.UninstallString).ToProcessStartInfo();
                        Debug.Assert(!startInfo.FileName.Contains(' ') || File.Exists(startInfo.FileName));

                        if (entry.UninstallerKind == UninstallerType.Nsis && !safeMode)
                            UpdateNsisStartInfo(startInfo, entry.DisplayName);
                    }
                    catch (FormatException)
                    {
                        fallBack = entry.UninstallString;
                    }
                }
                else
                {

                    throw new NoWayToUninstallException();
                }

                if (simulate)
                {
                    Thread.Sleep(SimulationDelay);
                    if (Debugger.IsAttached && new Random().Next(0, 2) == 0)
                        throw new IOException("Random failure for debugging");
                    return null;
                }

                if (fallBack != null)
                    return Process.Start(new ProcessStartInfo(fallBack) { UseShellExecute = true });

                if (startInfo != null)
                {
                    startInfo.UseShellExecute = true;
                    return Process.Start(startInfo);
                }


                throw new NoWayToUninstallException();
            }
            catch (IOException)
            {
                throw;
            }
            catch (NoWayToUninstallException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new FormatException(ex.Message, ex);
            }
        }

        internal static ProcessStartInfo CreateFolderStartInfo(ApplicationUninstallerEntry entry, string directory, bool quiet)
        {
            ArgumentNullException.ThrowIfNull(entry);
            if (entry.UninstallerKind != UninstallerType.SimpleDelete || entry.IsProtected ||
                !FolderRemoval.IsCandidate(entry.InstallLocation) || UninstallToolsGlobalConfig.IsKnownFolder(entry.InstallLocation) ||
                UninstallToolsGlobalConfig.IsSystemDirectory(entry.InstallLocation) || !Path.IsPathFullyQualified(directory))
                throw new IOException("Cannot verify an application-specific directory.");
            var helper = Path.Combine(directory, FolderRemoval.Executable);
            if (!File.Exists(helper) || FileSystemGuard.HasLink(helper))
                throw new IOException("The folder removal helper is unavailable.");
            var start = new ProcessStartInfo(helper);
            if (quiet) start.ArgumentList.Add("/Q");
            start.ArgumentList.Add(Path.TrimEndingDirectorySeparator(entry.InstallLocation));
            return start;
        }

        internal static ProcessStartInfo CreateStoreStartInfo(ApplicationUninstallerEntry entry, string helperDirectory)
        {
            if (entry == null) throw new ArgumentNullException(nameof(entry));
            if (string.IsNullOrWhiteSpace(helperDirectory) || !Path.IsPathFullyQualified(helperDirectory))
                throw new IOException("The store helper directory is unavailable.");
            var steam = entry.UninstallerKind == UninstallerType.Steam;
            if (!steam && entry.UninstallerKind != UninstallerType.Oculus)
                throw new ArgumentException("The entry is not a supported store application.", nameof(entry));
            var helper = Path.Combine(helperDirectory, (steam ? DiscoveryHelper.Steam : DiscoveryHelper.Oculus).FileName);
            if (!File.Exists(helper)) throw new IOException("The store helper is unavailable.");
            var start = new ProcessStartInfo(helper);
            if (steam)
            {
                if (!SteamFactory.TryGetAppId(entry.RatingId, out var appId))
                    throw new IOException("A valid Steam app ID is required.");
                start.ArgumentList.Add("uninstall");
                start.ArgumentList.Add(appId.ToString(CultureInfo.InvariantCulture));
            }
            else
            {
                var name = entry.RatingId;
                if (entry.IsProtected || !GameClient.IsSingleDirectoryName(name) ||
                    string.IsNullOrWhiteSpace(entry.InstallLocation) || !Path.IsPathFullyQualified(entry.InstallLocation))
                    throw new IOException("A valid non-core Oculus application and installation directory are required.");
                var location = Path.TrimEndingDirectorySeparator(Path.GetFullPath(entry.InstallLocation));
                var software = Path.GetDirectoryName(location);
                var library = software == null ? null : Path.GetDirectoryName(software);
                if (library == null || !string.Equals(Path.GetFileName(software), "Software", StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(Path.GetFileName(location), name, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("The Oculus installation is not a named application within a library.");
                start.ArgumentList.Add("/uninstall");
                start.ArgumentList.Add(name);
                start.ArgumentList.Add(library);
                start.ArgumentList.Add(entry.DisplayName ?? string.Empty);
            }
            return start;
        }

        public static bool QuietUninstallerIsCLI(this ApplicationUninstallerEntry entry)
        {
            if (!entry.QuietUninstallPossible) return false;
            switch (entry.UninstallerKind)
            {
                case UninstallerType.PowerShell:
                case UninstallerType.Steam:
                case UninstallerType.WindowsFeature:
                case UninstallerType.StoreApp:
                case UninstallerType.Oculus:
                    return true;

                default:
                    return entry.QuietUninstallString.StartsWith("cmd ", StringComparison.OrdinalIgnoreCase) ||
                        entry.QuietUninstallString.Contains("cmd.exe", StringComparison.OrdinalIgnoreCase);
            }
        }





        private static void UpdateNsisStartInfo(ProcessStartInfo startInfo, string entryName)
        {
            var dirName = Path.GetFileName(Path.GetDirectoryName(startInfo.FileName));
            if (!string.IsNullOrEmpty(startInfo.Arguments)

                || !Path.GetFileNameWithoutExtension(startInfo.FileName).Contains("uninst", StringComparison.InvariantCultureIgnoreCase)
                || (dirName != null && dirName.Equals("uninstall", StringComparison.InvariantCultureIgnoreCase)))
                return;

            var newName = PathTools.SanitizeFileName(entryName);
            if (newName.Length > 8) newName = newName.Substring(0, 8);
            newName += "_" + Path.GetFileName(startInfo.FileName);

            var originalDirectory = Path.GetDirectoryName(startInfo.FileName)?.TrimEnd('\\');
            Debug.Assert(originalDirectory != null);
            startInfo.Arguments = "_?=" + originalDirectory;

            var tempPath = Path.Combine(Path.GetTempPath(), newName);
            File.Copy(startInfo.FileName, tempPath, true);
            startInfo.FileName = tempPath;
        }










        public static int UninstallUsingMsi(this ApplicationUninstallerEntry entry, MsiUninstallModes mode,
            bool simulate)
        {
            try
            {
                ArgumentNullException.ThrowIfNull(entry);
                if (entry.BundleProviderKey == Guid.Empty) return -1;
                var startInfo = CreateMsiStartInfo(entry.BundleProviderKey, mode);
                if (simulate)
                {
                    Thread.Sleep(SimulationDelay);
                    return 0;
                }
                return startInfo.StartAndWait();
            }
            catch (IOException)
            {
                throw;
            }
            catch (NoWayToUninstallException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new FormatException(ex.Message, ex);
            }
        }

        private static ProcessStartInfo CreateMsiStartInfo(Guid productCode, MsiUninstallModes mode) =>
            mode switch
            {
                MsiUninstallModes.InstallModify => MsiProduct.CreateCommand(productCode, modify: true, quiet: false),
                MsiUninstallModes.Uninstall => MsiProduct.CreateCommand(productCode, modify: false, quiet: false),
                MsiUninstallModes.QuietUninstall => MsiProduct.CreateCommand(productCode, modify: false, quiet: true),
                _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown mode")
            };

        internal static string GetMsiString(Guid bundleProviderKey, MsiUninstallModes mode)
        {
            if (bundleProviderKey == Guid.Empty) return string.Empty;
            var start = CreateMsiStartInfo(bundleProviderKey, mode);
            return $"\"{start.FileName}\" {string.Join(' ', start.ArgumentList)}";
        }

        public static int Modify(this ApplicationUninstallerEntry entry, bool simulate)
        {
            try
            {
                if (string.IsNullOrEmpty(entry.ModifyPath)) return -1;

                var startInfo = ProcessTools.SeparateArgsFromCommand(entry.ModifyPath).ToProcessStartInfo();
                startInfo.UseShellExecute = false;
                if (simulate)
                {
                    Thread.Sleep(SimulationDelay);
                    return 0;
                }
                return startInfo.StartAndWait();
            }
            catch (IOException)
            {
                throw;
            }
            catch (InvalidOperationException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new FormatException(ex.Message, ex);
            }
        }
    }
}