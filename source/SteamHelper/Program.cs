/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Klocman;
using Microsoft.Win32.Interop;

namespace SteamHelper
{
    internal static class Program
    {

        [SuppressMessage("Globalization", "CA1303:Do not pass literals as localized parameters", Justification = "The helper output is a fixed command-line protocol.")]
        private static int Main(string[] args)
        {
            try
            {
                try { Console.OutputEncoding = Encoding.Unicode; }
                catch (IOException) {  }

                var options = ParseCommandlineArguments(args);

                switch (options.Query)
                {
                    case QueryType.GetInfo:
                        var appInfo = SteamApplicationInfo.FromAppId(options.AppId);
                        foreach (var property in typeof(SteamApplicationInfo).GetProperties(BindingFlags.Public | BindingFlags.Instance))
                            Console.WriteLine("{0} - {1}", property.Name, property.GetValue(appInfo, null) ?? "N/A");
                        break;

                    case QueryType.Uninstall:
                        return SteamUninstaller.UninstallSteamApp(options.AppId, options.Silent);

                    case QueryType.List:
                        if (!options.IncludeInfo)
                        {
                            foreach (var result in SteamInstallation.Instance.SteamAppsLocations
                                    .SelectMany(x => Directory.GetFiles(x, @"appmanifest_*.acf"))
                                    .Select(path => SteamApplicationInfo.TryGetManifestAppId(Path.GetFileName(path), out var appId) ? (int?)appId : null)
                                    .Where(appId => appId.HasValue)
                                    .Select(appId => appId.GetValueOrDefault())
                                    .Distinct()
                                    .OrderBy(appId => appId))
                                Console.WriteLine(result);
                        }
                        else
                        {
                            var query = from appsLocStr in SteamInstallation.Instance.SteamAppsLocations
                                        let appsLocation = new DirectoryInfo(appsLocStr)
                                        from manifest in appsLocation.GetFiles(@"appmanifest_*.acf")
                                        let info = SteamApplicationInfo.FromAppManifest(manifest, appsLocation)
                                        where info != null
                                        orderby info.AppId
                                        select info;
                            foreach (var applicationInfo in query)
                                Console.WriteLine(HelperTools.ObjectToConsoleOutput(applicationInfo, CultureInfo.InvariantCulture));
                        }

                        break;

                    case QueryType.SteamDir:
                        Console.WriteLine(SteamInstallation.Instance.InstallationDirectory);
                        break;

                    default:
                        throw new InvalidOperationException("Unsupported query type: " + options.Query);
                }
            }
            catch (OperationCanceledException)
            {
                return (int)ResultWin32.ERROR_CANCELLED;
            }
            catch (FormatException ex)
            {
                LogWriter.WriteExceptionToLog(ex);
                return (int)ResultWin32.ERROR_BAD_ARGUMENTS;
            }
            catch (Exception ex)
            {
                LogWriter.WriteExceptionToLog(ex);
                return (int)ResultWin32.ERROR_UNEXP_NET_ERR;
            }
            return (int)ResultWin32.ERROR_SUCCESS;
        }

        internal static CommandOptions ParseCommandlineArguments(IEnumerable<string> args)
        {
            ArgumentNullException.ThrowIfNull(args);
            var queryType = QueryType.None;
            var silentSwitch = false;
            var infoSwitch = false;
            var appId = 0;

            foreach (var arg in args)
            {
                switch (arg.ToUpperInvariant())
                {
                    case @"U":
                    case @"UNINSTALL":
                        if (queryType != QueryType.None) throw new FormatException(@"Multiple commands specified");
                        queryType = QueryType.Uninstall;
                        break;

                    case @"I":
                    case @"INFO":
                        if (queryType != QueryType.None) throw new FormatException(@"Multiple commands specified");
                        queryType = QueryType.GetInfo;
                        break;

                    case @"/I":
                    case @"/INFO":
                        if (queryType != QueryType.List) throw new FormatException(@"/info must follow the list command");
                        infoSwitch = true;
                        break;

                    case @"/S":
                    case @"/SILENT":
                        if (queryType != QueryType.Uninstall) throw new FormatException(@"/silent must follow the uninstall command");
                        silentSwitch = true;
                        break;

                    case @"L":
                    case @"LIST":
                        if (queryType != QueryType.None) throw new FormatException(@"Multiple commands specified");
                        queryType = QueryType.List;
                        break;

                    case @"STEAM":
                        if (queryType != QueryType.None) throw new FormatException(@"Multiple commands specified");
                        queryType = QueryType.SteamDir;
                        break;

                    default:
                        if (appId != default(int)) throw new FormatException(@"Multiple AppIDs specified");
                        if (!int.TryParse(arg, out appId)) throw new FormatException($@"Unknown argument: {arg}");
                        break;
                }
            }

            if (queryType == QueryType.None)
                throw new FormatException(@"No commands specified");

            if (queryType != QueryType.List
                && queryType != QueryType.SteamDir
                && appId == default(int))
                throw new FormatException(@"No AppID specified");

            return new CommandOptions(queryType, silentSwitch, infoSwitch, appId);
        }

        internal readonly record struct CommandOptions(QueryType Query, bool Silent, bool IncludeInfo, int AppId);

        internal enum QueryType
        {
            None,
            Uninstall,
            GetInfo,
            List,
            SteamDir
        }
    }
}