/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.Diagnostics;
using Klocman.Extensions;
using Klocman.Tools;
using Microsoft.Win32;

namespace UninstallTools.Startup.Browser
{
    public static class BrowserEntryFactory
    {
        internal const string AutorunsDisabledKeyName = "AutorunsDisabled";

        private static readonly string[] RegistryStartupPoints =
        {
            @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Browser Helper Objects",
            @"HKEY_LOCAL_MACHINE\SOFTWARE\Wow6432Node\Microsoft\Windows\CurrentVersion\explorer\Browser Helper Objects"
        };

        private const string ClsidPath = @"HKEY_LOCAL_MACHINE\SOFTWARE\Classes\CLSID";

        internal static bool Matches(BrowserHelperEntry entry)
        {
            if (!Array.Exists(RegistryStartupPoints, path => string.Equals(path, entry.ParentLongName, StringComparison.OrdinalIgnoreCase)) ||
                !Guid.TryParseExact(entry.EntryLongName, "B", out _)) return false;
            using var cls = RegistryTools.OpenRegistryKey(ClsidPath + "\\" + entry.EntryLongName);
            using var server = cls?.OpenSubKey("InProcServer32") ?? cls?.OpenSubKey("InProcServer");
            return server != null && string.Equals(server.GetStringSafe(null), entry.Command, StringComparison.Ordinal);
        }

        public static IEnumerable<BrowserHelperEntry> GetBrowserHelpers()
        {
            using (var clsidKey = RegistryTools.OpenRegistryKey(ClsidPath))
            {
                if (clsidKey == null) yield break;
                foreach (var registryStartupPoint in RegistryStartupPoints)
                {
                    RegistryKey mainKey;

                    try
                    {
                        mainKey = RegistryTools.OpenRegistryKey(registryStartupPoint);
                        if (mainKey == null) continue;
                    }
                    catch (UnauthorizedAccessException e)
                    {
                        Trace.WriteLine($"Failed to read reg key {registryStartupPoint}: " + e);
                        continue;
                    }

                    using (mainKey)
                    {
                        foreach (var browserHelperEntry in
                            GatherBrowserHelpersFromKey(mainKey, clsidKey, registryStartupPoint, false))
                            yield return browserHelperEntry;

                        using (var disabledKey = mainKey.OpenSubKey(AutorunsDisabledKeyName))
                        {
                            if (disabledKey == null) continue;

                            foreach (var browserHelperEntry in
                                GatherBrowserHelpersFromKey(disabledKey, clsidKey, registryStartupPoint, true))
                                yield return browserHelperEntry;
                        }
                    }
                }
            }
        }

        private static IEnumerable<BrowserHelperEntry> GatherBrowserHelpersFromKey(RegistryKey workingKey,
            RegistryKey clsidKey,
            string registryStartupPoint, bool disabled)
        {
            foreach (var registryKey in workingKey.GetSubKeyNames())
            {
                if (!Guid.TryParseExact(registryKey, "B", out _)) continue;
                using (var classKey = clsidKey.OpenSubKey(registryKey))
                {
                    var name = classKey?.GetStringSafe(null);
                    if (string.IsNullOrEmpty(name))
                        continue;

                    string command;
                    using (var runKey = classKey.OpenSubKey("InProcServer32") ?? classKey.OpenSubKey("InProcServer"))
                    {
                        command = runKey?.GetStringSafe(null);
                    }

                    if (string.IsNullOrWhiteSpace(command)) continue;
                    yield return new BrowserHelperEntry(name, command,
                        registryStartupPoint, registryKey, disabled, workingKey.Name.Contains("Wow6432Node", StringComparison.OrdinalIgnoreCase));
                }
            }
        }
    }
}