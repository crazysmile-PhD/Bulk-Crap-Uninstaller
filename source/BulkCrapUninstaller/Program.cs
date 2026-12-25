/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using System;
using System.Diagnostics;
using System.IO;
using System.Security;
using BulkCrapUninstaller.Properties;
using Klocman;
using Klocman.Binding.Settings;
using Klocman.Forms.Tools;
using Microsoft.Win32;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Factory.InfoAdders;
using UninstallTools.Uninstaller;

namespace BulkCrapUninstaller
{
    internal static class Program
    {
        private const string Name = "BCUninstaller";
        private const string InstallKey = "{f4fef76c-1aa9-441c-af7e-d27f58d898d1}_is1";
        private static readonly Lazy<ApplicationInfoCacheSession> InfoCacheSession =
            new(() => new ApplicationInfoCacheSession(UninstallToolsGlobalConfig.AppInfoCachePath));
        internal static ApplicationInfoCacheSession AppInfoCache => InfoCacheSession.Value;

        public static DirectoryInfo AssemblyLocation { get; } = new(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory));
        public static Version AssemblyVersion { get; } = typeof(Program).Assembly.GetName().Version
            ?? throw new InvalidOperationException("Missing application version.");
#if DEBUG
        public static bool EnableDebug => true;
#else
        public static bool EnableDebug => Debugger.IsAttached;
#endif
        public static string InstalledRegistryKeyName { get; } = FindRegistration();
        public static bool IsInstalled { get; internal set; } = InstalledRegistryKeyName.Length != 0;
        internal static string ConfigFileFullname { get; } = Path.Combine(AssemblyLocation.FullName, Name + ".settings");

        internal static void PrepareSettings()
        {
            PortableSettingsProvider.AppSettingsPathOverride = AssemblyLocation.FullName;
            PortableSettingsProvider.ApplicationNameOverride = Name;
            Settings.Default.Reload();
        }

        private const string RegistrationPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\" + InstallKey;

        internal static ProcessStartInfo SelfUninstallCommand()
        {
            using var key = Registry.LocalMachine.OpenSubKey(RegistrationPath);
            return SelfUninstallCommand(AssemblyLocation.FullName,
                key?.GetValue(RegistryFactory.RegistryNameInstallLocation, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string,
                key?.GetValue(RegistryFactory.RegistryNameUninstallString, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string);
        }

        internal static ProcessStartInfo SelfUninstallCommand(string directory, string? registered, string? command)
        {
            if (!MatchesInstallLocation(registered, directory)) throw new NoWayToUninstallException();
            var start = UninstallManager.ConfiguredCommand(command);
            if (start.Arguments.Length != 0 || !MatchesInstallLocation(Path.GetDirectoryName(start.FileName), directory) ||
                !UninstallerTypeAdder.IsInnoUninstaller(start.FileName) ||
                FileSystemGuard.HasLink(Path.ChangeExtension(start.FileName, ".dat")))
                throw new NoWayToUninstallException();
            return start;
        }

        private static string FindRegistration()
        {
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(RegistrationPath);
                if (key?.GetValue(RegistryFactory.RegistryNameInstallLocation) is string path &&
                    MatchesInstallLocation(path, AssemblyLocation.FullName))
                    return InstallKey;
            }
            catch (Exception ex) when (ex is IOException or SecurityException or UnauthorizedAccessException)
            {
                Trace.WriteLine(ex);
            }
            return string.Empty;
        }

        internal static bool MatchesInstallLocation(string? registered, string appDirectory) =>
            !string.IsNullOrWhiteSpace(registered) &&
            string.Equals(Path.TrimEndingDirectorySeparator(registered), Path.TrimEndingDirectorySeparator(appDirectory),
                StringComparison.OrdinalIgnoreCase);

        public static void ClearCaches(bool showErrors)
        {
            try
            {
                AppInfoCache.Clear();
            }
            catch (Exception systemException) when (ExternalFailure.Path(systemException))
            {
                if (showErrors)
                    PremadeDialogs.GenericError(systemException);
                else
                    Console.WriteLine(systemException);
            }
        }

    }
}