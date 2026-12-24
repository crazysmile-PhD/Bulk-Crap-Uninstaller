/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Globalization;
using Klocman;
using Klocman.Extensions;
using Klocman.Tools;
using Klocman.WindowsInstaller;
using UninstallTools.Factory;

namespace UninstallTools.Uninstaller
{
    public static class UninstallManager
    {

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

#nullable enable
        public static Process? RunUninstaller(this ApplicationUninstallerEntry entry) =>
            RunUninstaller(entry, silentIfAvailable: false, simulate: false);

        public static Process? RunUninstaller(this ApplicationUninstallerEntry entry, bool silentIfAvailable, bool simulate)
        {
            var start = CreateStartInfo(entry, silentIfAvailable, UninstallToolsGlobalConfig.AssemblyLocation);
            return simulate ? null : Process.Start(start);
        }

        internal static ProcessStartInfo CreateStartInfo(ApplicationUninstallerEntry entry, bool preferQuiet, string helpers)
        {
            ArgumentNullException.ThrowIfNull(entry);
            if (entry.Package is { } package)
            {
                if (entry.IsProtected || entry.SystemComponent) throw new InvalidOperationException("Protected package.");
                return package.StartInfo();
            }
            if (entry.UninstallerKind == UninstallerType.Chocolatey)
                throw new InvalidOperationException("Missing Chocolatey package identity.");
            var quiet = preferQuiet && entry.QuietUninstallPossible;
            if (entry.UninstallerKind is UninstallerType.Steam or UninstallerType.Oculus or UninstallerType.StoreApp)
                return CreateStoreStartInfo(entry, helpers);
            if (entry.UninstallerKind == UninstallerType.SimpleDelete)
                return CreateFolderStartInfo(entry, helpers, quiet);

            var command = quiet ? entry.QuietUninstallString : entry.UninstallString;
            if (MsiCommand.IsHost(command) || (string.IsNullOrEmpty(command) && entry.CanGenerateMsiCommand))
            {
                if (!entry.CanGenerateMsiCommand ||
                    (!string.IsNullOrEmpty(command) && !MsiCommand.Targets(command, entry.BundleProviderKey)))
                    throw new NoWayToUninstallException();
                return MsiProduct.CreateCommand(entry.BundleProviderKey, modify: false, quiet);
            }

            // Never ask the shell to guess what an invalid or ambiguous command means.
            if (string.IsNullOrWhiteSpace(command) || command.AsSpan().IndexOfAny('\0', '\r', '\n') >= 0 ||
                !ProcessStartCommand.TryParse(command, out var parsed) || string.IsNullOrWhiteSpace(parsed.FileName) ||
                MsiCommand.IsHostName(parsed.FileName) ||
                parsed.FileName.EndsWith(".msi", StringComparison.OrdinalIgnoreCase) ||
                parsed.FileName.EndsWith(".msp", StringComparison.OrdinalIgnoreCase))
                throw new NoWayToUninstallException();

            var start = parsed.ToProcessStartInfo();
            if (quiet && entry.QuietUninstallerIsCLI()) start.WindowStyle = ProcessWindowStyle.Minimized;
            return start;
        }
#nullable restore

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
            ArgumentNullException.ThrowIfNull(entry);
            if (string.IsNullOrWhiteSpace(helperDirectory) || !Path.IsPathFullyQualified(helperDirectory))
                throw new IOException("The store helper directory is unavailable.");
            var source = entry.UninstallerKind switch
            {
                UninstallerType.StoreApp => DiscoveryHelper.Store,
                UninstallerType.Steam => DiscoveryHelper.Steam,
                UninstallerType.Oculus => DiscoveryHelper.Oculus,
                _ => throw new ArgumentException("The entry is not a supported store application.", nameof(entry))
            };
            var helper = Path.Combine(helperDirectory, source.FileName);
            if (!File.Exists(helper) || FileSystemGuard.HasLink(helper)) throw new IOException("The store helper is unavailable.");
            var start = new ProcessStartInfo(helper);
            if (entry.UninstallerKind == UninstallerType.StoreApp)
            {
                var fullName = entry.CacheIdOverride;
                if (entry.IsProtected || entry.SystemComponent || !StorePackage.IsFullName(fullName))
                    throw new IOException("An installed, unprotected package identity is required.");
                start.ArgumentList.Add("/uninstall");
                start.ArgumentList.Add(fullName);
            }
            else if (entry.UninstallerKind == UninstallerType.Steam)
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
            if (string.IsNullOrWhiteSpace(entry.QuietUninstallString)) return false;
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

        public static int UninstallUsingMsi(this ApplicationUninstallerEntry entry, MsiUninstallModes mode,
            bool simulate)
        {
            try
            {
                ArgumentNullException.ThrowIfNull(entry);
                if (!entry.CanGenerateMsiCommand) throw new NoWayToUninstallException();
                var startInfo = CreateMsiStartInfo(entry.BundleProviderKey, mode);
                if (simulate) return 0;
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
                if (simulate) return 0;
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