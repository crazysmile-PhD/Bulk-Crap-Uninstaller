/*
    Copyright (c) 2018 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using Klocman;

namespace UninstallTools.Factory
{
    // The executable names are also part of saved uninstall commands and the public CLI.
    internal sealed class DiscoveryHelper
    {
        internal static readonly DiscoveryHelper Oculus = new("OculusHelper.exe", "/query");
        internal static readonly DiscoveryHelper Script = new("ScriptHelper.exe", "list");
        internal static readonly DiscoveryHelper Steam = new("SteamHelper.exe", "l /i");
        internal static readonly DiscoveryHelper Store = new("StoreAppHelper.exe", "/query");

        private DiscoveryHelper(string fileName, string query)
        {
            FileName = fileName;
            Query = query;
        }

        internal string FileName { get; }
        internal string Query { get; }
        internal string ExecutablePath => Path.Combine(UninstallToolsGlobalConfig.AssemblyLocation, FileName);

        // A successful Steam query can have zero games while the client is still installed.
        internal bool TryQuery(out IEnumerable<Dictionary<string, string>> records, CancellationToken cancellationToken = default)
        {
            records = [];
            if (!File.Exists(ExecutablePath)) return false;
            var output = DiscoveryQuery.Read(new ProcessStartInfo(ExecutablePath, Query), Encoding.Unicode, cancellationToken);
            if (string.IsNullOrEmpty(output)) return this == Steam;

            records = ParseRecords(output);
            return true;
        }

        // The location probe also fails when Steam is not installed. Listing games is a required query.
        internal static string ProbeSteamLocation(CancellationToken cancellationToken = default) =>
            File.Exists(Steam.ExecutablePath)
                ? DiscoveryQuery.Read(new ProcessStartInfo(Steam.ExecutablePath, "steam"), Encoding.Unicode, cancellationToken, optionalProbe: true)
                : null;

        internal static string CheckOutput(string filename, int exitCode, string output, bool optionalProbe = false)
        {
            if (exitCode == 0) return output;
            if (optionalProbe && exitCode == 59) return null; // SteamHelper: Steam is not installed.
            // The discovery coordinator reports this failure and continues with the other sources.
            throw new IOException($"{Path.GetFileName(filename)} exited with code 0x{exitCode:X8}.");
        }

        internal static IEnumerable<Dictionary<string, string>> ParseRecords(string output) =>
            HelperRecordReader.Read(output);
    }
}
