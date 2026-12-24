/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Xml.Linq;
using BulkCrapUninstaller.Forms;
using BulkCrapUninstaller.Properties;
using Klocman.Extensions;
using Klocman.Forms.Tools;
using Klocman.Tools;
using Microsoft.Win32;
using UninstallTools;
using UninstallTools.Factory;

namespace BulkCrapUninstaller
{

    public static class Program
    {
        private static DirectoryInfo _assemblyLocation;
        private static string _installedRegistryKeyName;
        private static bool? _isInstalled;
        private static readonly Lazy<ApplicationInfoCacheSession> InfoCacheSession =
            new(() => new ApplicationInfoCacheSession(UninstallToolsGlobalConfig.AppInfoCachePath));
        internal static ApplicationInfoCacheSession AppInfoCache => InfoCacheSession.Value;

        public static DirectoryInfo AssemblyLocation
        {
            get
            {
                if (_assemblyLocation == null)
                {
                    var location = Assembly.GetAssembly(typeof(Program))?.Location;
                    if (location == null) throw new InvalidOperationException("Failed to get entry assembly location");
                    if (Path.HasExtension(location))
                        location = PathTools.GetDirectory(location);
                    _assemblyLocation = new DirectoryInfo(location);
                }
                return _assemblyLocation;
            }
        }

        public static Version AssemblyVersion => Assembly.GetExecutingAssembly().GetName().Version;




        public static bool EnableDebug => Debugger.IsAttached || Settings.Default.Debug;





        public static string InstalledRegistryKeyName
        {
            get
            {
                if (_installedRegistryKeyName == null)
                    GetInstalledRegKey();
                return _installedRegistryKeyName;
            }
        }

        public static bool IsAfterUpgrade { get; private set; }




        public static bool IsInstalled
        {
            get
            {
                if (!_isInstalled.HasValue)
                    _isInstalled = InstalledRegistryKeyName.IsNotEmpty();
                return _isInstalled.Value;
            }
            internal set { _isInstalled = value; }
        }

        internal static string ConfigFileFullname { get; private set; }





        internal static void PrepareSettings()
        {
            const string exeName = "BCUninstaller";

            IsAfterUpgrade = false;
            try
            {
                var settingsDir = AssemblyLocation.FullName;
                ConfigFileFullname = Path.Combine(settingsDir, exeName + ".settings");

                PortableSettingsProvider.PortableSettingsProvider.AppSettingsPathOverride = settingsDir;
                PortableSettingsProvider.PortableSettingsProvider.ApplicationNameOverride = exeName;

                var settingsXmlDocument = XDocument.Parse(File.ReadAllText(ConfigFileFullname));
                if (settingsXmlDocument.Root == null) throw new FormatException("Missing root element");
                
                var result = settingsXmlDocument.Root.Element("MiscVersion");
                if (result == null) throw new FormatException("Invalid version number");
                if (result.Value.Equals("Reset")) throw new OperationCanceledException("Settings reset was requested");

                if (!string.IsNullOrWhiteSpace(result.Value) && new Version(result.Value) < AssemblyVersion)
                    IsAfterUpgrade = true;



                Settings.Default.Reload();
                Settings.Default.AdvancedSimulate = Settings.Default.AdvancedSimulate;
            }
            catch (Exception ex)
            {
                if (ex is FileNotFoundException)
                    Console.WriteLine(@"Settings file not found, creating new one.");
                else if (ex is not OperationCanceledException)
                    Console.WriteLine(@"Failed to load settings from the config file: " + ex);

                File.Delete(ConfigFileFullname);
                Settings.Default.Reload();
            }



            if (IsAfterUpgrade)
                ClearCaches(false);
        }




        private static void GetInstalledRegKey()
        {

            const string appId = "f4fef76c-1aa9-441c-af7e-d27f58d898d1";
            const string regUninstallersKeyDirect = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

            try
            {
                using var regKey = Registry.LocalMachine.OpenSubKey(regUninstallersKeyDirect);

                if (regKey == null)
                    throw new ArgumentException("Could not open Software registry key");

                var keyNames = regKey.GetSubKeyNames().Where(x => x.Contains(appId, StringComparison.InvariantCultureIgnoreCase));

                foreach (var keyName in keyNames)
                {
                    using var subKey = regKey.OpenSubKey(keyName, true);

                    var installLocation = subKey?.GetStringSafe(RegistryFactory.RegistryNameInstallLocation);
                    if (string.IsNullOrEmpty(installLocation)) continue;

                    if (PathTools.SubPathIsInsideBasePath(installLocation, AssemblyLocation.FullName, true, true))
                    {

                        _installedRegistryKeyName = keyName;


                        subKey.SetValue("DisplayVersion", AssemblyVersion.ToString(), RegistryValueKind.String);
                    }
                }
            }
            catch
            {
                _installedRegistryKeyName = String.Empty;
            }
        }

        public static void ClearCaches(bool showErrors)
        {
            try
            {
                MainWindow.CertificateCache.ClearChache();
                AppInfoCache.Clear();
            }
            catch (SystemException systemException)
            {
                if (showErrors)
                    PremadeDialogs.GenericError(systemException);
                else
                    Console.WriteLine(systemException);
            }
        }

    }
}