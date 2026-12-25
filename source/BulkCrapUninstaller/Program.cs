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
using Klocman.WindowsInstaller;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Uninstaller;

namespace BulkCrapUninstaller
{
    internal static class Program
    {
        private const string Name = "BCUninstaller";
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
        internal static Guid InstalledProduct { get; } = FindRegistration();
        public static bool IsInstalled => InstalledProduct != Guid.Empty;
        internal static string ConfigFileFullname { get; } = Path.Combine(AssemblyLocation.FullName, Name + ".settings");

        internal static void PrepareSettings()
        {
            PortableSettingsProvider.AppSettingsPathOverride = AssemblyLocation.FullName;
            PortableSettingsProvider.ApplicationNameOverride = Name;
            Settings.Default.Reload();
        }

        internal static ProcessStartInfo SelfUninstallCommand() =>
            SelfUninstallCommand(InstalledProduct, FindRegistration());

        internal static ProcessStartInfo SelfUninstallCommand(Guid original, Guid current)
        {
            if (original == Guid.Empty || current != original) throw new NoWayToUninstallException();
            return MsiProduct.CreateCommand(original, modify: false, quiet: false);
        }

        private static Guid FindRegistration()
        {
            try
            {
                var directory = AssemblyLocation.FullName;
                var product = BcuInstallation.Find(directory);
                if (product != Guid.Empty && !FileSystemGuard.HasLink(Path.Combine(directory, BcuInstallation.Executable)))
                    return product;
            }
            catch (Exception ex) when (ex is IOException or SecurityException or UnauthorizedAccessException)
            {
                Trace.WriteLine(ex);
            }
            return Guid.Empty;
        }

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