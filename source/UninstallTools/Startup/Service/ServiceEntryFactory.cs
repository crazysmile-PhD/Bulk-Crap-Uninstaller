/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Security;
using Klocman.Native;
using Klocman.Tools;

namespace UninstallTools.Startup.Service
{
    internal static class ServiceEntryFactory
    {
        public static IEnumerable<ServiceEntry> GetServiceEntries()
        {
            var results = new List<ServiceEntry>();
            try
            {
                var windowsDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                using var searcher = new ManagementObjectSearcher(@"root\CIMV2",
                    "SELECT Name, DisplayName, ServiceType, PathName FROM Win32_Service");
                using var services = searcher.Get();
                foreach (ManagementBaseObject service in services)
                {
                    using (service)
                    {
                        if (service["ServiceType"] is not string type || service["PathName"] is not string command ||
                            !IsApplicationService(type, command, windowsDirectory) || service["Name"] is not string name)
                            continue;

                        results.Add(new ServiceEntry(name, service["DisplayName"] as string ?? name, command));
                    }
                }
            }
            catch (Exception ex) when (ex is TypeInitializationException or ManagementException or ExternalException or PlatformNotSupportedException)
            {
                Trace.WriteLine(@"Error while gathering services - " + ex);
            }

            return results;
        }

        internal static bool IsApplicationService(string type, string command, string windowsDirectory) =>
            type.Contains("Process", StringComparison.Ordinal) &&
            !string.IsNullOrWhiteSpace(command) && !string.IsNullOrWhiteSpace(windowsDirectory) &&
            !command.Contains(windowsDirectory, StringComparison.InvariantCultureIgnoreCase) &&
            !command.Contains("%SystemRoot%", StringComparison.OrdinalIgnoreCase) &&
            !command.Contains("%windir%", StringComparison.OrdinalIgnoreCase);

        public static void EnableService(string serviceName, bool newState)
        {
            using var service = GetServiceObject(serviceName);
            using var inParams = service.GetMethodParameters("ChangeStartMode");
            inParams["StartMode"] = newState ? "Automatic" : "Disabled";
            using var result = service.InvokeMethod("ChangeStartMode", inParams, new InvokeMethodOptions { Timeout = TimeSpan.FromMinutes(1) });
            CheckReturnValue(result);
        }

        public static bool IsAutomaticStartDisabled(string serviceName)
        {
            using var service = GetServiceObject(serviceName);
            return service["StartMode"] as string != "Auto";
        }

        public static void DeleteService(string serviceName)
        {
            try { EnableService(serviceName, false); }
            catch (ManagementException) { }

            using var service = GetServiceObject(serviceName);
            using var result = service.InvokeMethod("Delete", null, new InvokeMethodOptions { Timeout = TimeSpan.FromMinutes(1) });
            CheckReturnValue(result, 16);
        }

        private static void CheckReturnValue(ManagementBaseObject outParams, params UInt32[] ignoredCodes)
        {
            if (outParams == null) return;

            var exitCode = (UInt32)outParams["ReturnValue"];
            if (exitCode == 0 || ignoredCodes.Any(x => x == exitCode)) return;

            if (exitCode == 2)
                throw new SecurityException("The user does not have the necessary access.");

            throw new ManagementException("Action failed with return value " + outParams["ReturnValue"] +
                ". Check return codes of Win32_Service class methods for more information.");
        }

        private static ManagementObject GetServiceObject(string serviceName)
        {
            return new ManagementObject("root\\CIMV2",
                $"Win32_Service.Name='{serviceName}'", new ObjectGetOptions { Timeout = TimeSpan.FromMinutes(1) });
        }
    }
}