#nullable enable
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
            ArgumentNullException.ThrowIfNull(entry);
            if (string.IsNullOrWhiteSpace(newName) || PathTools.HasInvalidPathCharacters(newName) ||
                !entry.IsRegistered || entry.IsProtected || entry.SystemComponent ||
                entry.Registration is not { Protected: false } registration) return false;
            using var key = RegistryTools.OpenRegistryKey(registration.Path, writable: true);
            if (key == null || !RegisteredAction.Matches(entry, key)) return false;
            key.SetValue(RegistryFactory.RegistryNameDisplayName, newName);
            return true;
        }

        public static BulkUninstallTask CreateBulkUninstallTask(IReadOnlyList<BulkUninstallEntry> targets,
            BulkUninstallConfiguration configuration)
        {
            return new BulkUninstallTask(targets, configuration);
        }

        public static Process? RunUninstaller(this ApplicationUninstallerEntry entry) =>
            RunUninstaller(entry, silentIfAvailable: false, simulate: false);

        public static Process? RunUninstaller(this ApplicationUninstallerEntry entry, bool silentIfAvailable, bool simulate)
        {
            var start = CreateStartInfo(entry, silentIfAvailable, UninstallToolsGlobalConfig.AssemblyLocation);
            if (simulate) return null;
            RegisteredAction.VerifyBeforeLaunch(entry);
            return Process.Start(start);
        }

        internal static bool UsesStoreHelper(UninstallerType kind) =>
            kind is UninstallerType.Steam or UninstallerType.Oculus or UninstallerType.StoreApp;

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
            if (UsesStoreHelper(entry.UninstallerKind))
                return CreateStoreStartInfo(entry, helpers);
            if (entry.UninstallerKind == UninstallerType.SimpleDelete)
                return CreateFolderStartInfo(entry, helpers, quiet);

            if (!quiet && !entry.CanUninstallInteractively)
                throw new NoWayToUninstallException(Properties.Localisation.UninstallError_NoInteractiveCommand);
            var command = quiet ? entry.QuietUninstallString : entry.UninstallString;
            if (MsiCommand.IsHost(command) || (string.IsNullOrWhiteSpace(command) && entry.CanGenerateMsiCommand))
            {
                if (!MatchesMsiProduct(entry, command)) throw new NoWayToUninstallException();
                return MsiProduct.CreateCommand(entry.BundleProviderKey, modify: false, quiet);
            }

            var start = ExecutableCommand(command);
            if (quiet && entry.QuietUninstallerIsCLI()) start.WindowStyle = ProcessWindowStyle.Minimized;
            return start;
        }

        internal static ProcessStartInfo ConfiguredCommand(string? command)
        {
            var start = ExecutableCommand(command, allowSystemAliases: false);
            if (!File.Exists(start.FileName) || FileSystemGuard.HasLink(start.FileName))
                throw new NoWayToUninstallException();
            return start;
        }

        private static ProcessStartInfo ExecutableCommand(string? command, bool allowSystemAliases = true) =>
            ResolveExecutable(command, allowSystemAliases) ?? throw new NoWayToUninstallException();

        private static bool MatchesMsiProduct(ApplicationUninstallerEntry entry, string? command) =>
            entry.CanGenerateMsiCommand && (string.IsNullOrWhiteSpace(command) ||
                MsiCommand.Targets(command, entry.BundleProviderKey));

        internal static bool CanResolveCommand(ApplicationUninstallerEntry entry, string? command) =>
            MsiCommand.IsHost(command) || string.IsNullOrWhiteSpace(command)
                ? MatchesMsiProduct(entry, command)
                : ResolveExecutable(command, allowSystemAliases: true) is { } start && File.Exists(start.FileName);

        private static ProcessStartInfo? ResolveExecutable(string? command, bool allowSystemAliases)
        {
            if (!ProcessStartCommand.TryParse(command, out var parsed) || MsiCommand.IsHostName(parsed.FileName))
                return null;
            var file = ResolveExecutablePath(parsed.FileName, allowSystemAliases);
            return file == null ? null : new ProcessStartInfo(file, parsed.Arguments) { UseShellExecute = false };
        }

        internal static bool SameCommand(ProcessStartCommand left, ProcessStartCommand right)
        {
            if (left.Arguments != right.Arguments) return false;
            if (string.Equals(left.FileName, right.FileName, StringComparison.OrdinalIgnoreCase)) return true;
            var first = PathTools.NormalizeFilesystemPathForComparison(ResolveExecutablePath(left.FileName, true));
            var second = PathTools.NormalizeFilesystemPathForComparison(ResolveExecutablePath(right.FileName, true));
            return first != null && string.Equals(first, second, StringComparison.OrdinalIgnoreCase);
        }

        private static string? ResolveExecutablePath(string name, bool allowSystemAliases)
        {
            string? file = name;
            if (!Path.IsPathFullyQualified(file))
            {
                if (!allowSystemAliases) return null;
                file = file.ToUpperInvariant() switch
                {
                    "CMD" or "CMD.EXE" => Path.Combine(Environment.SystemDirectory, "cmd.exe"),
                    "RUNDLL32" or "RUNDLL32.EXE" => Path.Combine(Environment.SystemDirectory, "rundll32.exe"),
                    "POWERSHELL" or "POWERSHELL.EXE" => WindowsCommands.PowerShell,
                    _ => null
                };
            }
            if (file == null || !file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
                !WindowsCommands.IsDrivePath(file) ||
                PathTools.HasInvalidPathCharacters(file)) return null;
            return file;
        }

        internal static ProcessStartInfo CreateFolderStartInfo(ApplicationUninstallerEntry entry, string directory, bool quiet)
        {
            ArgumentNullException.ThrowIfNull(entry);
            if (entry.UninstallerKind != UninstallerType.SimpleDelete || entry.IsProtected ||
                !FolderRemoval.IsCandidate(entry.InstallLocation) || UninstallToolsGlobalConfig.IsKnownFolder(entry.InstallLocation) ||
                UninstallToolsGlobalConfig.IsSystemDirectory(entry.InstallLocation))
                throw new IOException("Cannot verify an application-specific directory.");
            var helper = FolderRemoval.FindHelper(directory);
            if (helper == null)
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
            ArgumentNullException.ThrowIfNull(entry);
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
            ArgumentNullException.ThrowIfNull(entry);
            if (!entry.CanGenerateMsiCommand ||
                (mode == MsiUninstallModes.InstallModify && entry.Registration?.NoModify == true))
                throw new NoWayToUninstallException();
            var startInfo = CreateMsiStartInfo(entry.BundleProviderKey, mode);
            if (simulate) return 0;
            RegisteredAction.VerifyBeforeLaunch(entry);
            return startInfo.StartAndWait();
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
            ArgumentNullException.ThrowIfNull(entry);
            var start = CreateModifyStartInfo(entry);
            if (simulate) return 0;
            RegisteredAction.VerifyBeforeLaunch(entry);
            return start.StartAndWait();
        }

        internal static ProcessStartInfo CreateModifyStartInfo(ApplicationUninstallerEntry entry)
        {
            if (entry.IsProtected || entry.Registration?.NoModify == true ||
                string.IsNullOrWhiteSpace(entry.ModifyPath)) throw new NoWayToUninstallException();
            if (MsiCommand.IsHost(entry.ModifyPath))
            {
                if (!entry.CanGenerateMsiCommand || !MsiCommand.Targets(entry.ModifyPath, entry.BundleProviderKey))
                    throw new NoWayToUninstallException();
                return MsiProduct.CreateCommand(entry.BundleProviderKey, modify: true, quiet: false);
            }
            return ExecutableCommand(entry.ModifyPath);
        }
    }
}