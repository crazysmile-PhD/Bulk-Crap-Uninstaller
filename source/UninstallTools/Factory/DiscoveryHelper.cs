/*
    Copyright (c) 2018 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using Klocman.Extensions;

namespace UninstallTools.Factory
{
    // The executable names are also part of saved uninstall commands and the public CLI.
    internal sealed class DiscoveryHelper
    {
        internal static readonly DiscoveryHelper Oculus = new("OculusHelper.exe", "/query");
        internal static readonly DiscoveryHelper Script = new("ScriptHelper.exe", "list");
        internal static readonly DiscoveryHelper Steam = new("SteamHelper.exe", "l /i");
        internal static readonly DiscoveryHelper Store = new("StoreAppHelper.exe", "/query");
        internal static readonly DiscoveryHelper WindowsUpdate = new("WinUpdateHelper.exe", "list");

        private DiscoveryHelper(string fileName, string query)
        {
            FileName = fileName;
            Query = query;
        }

        internal string FileName { get; }
        internal string Query { get; }
        internal string ExecutablePath => Path.Combine(UninstallToolsGlobalConfig.AssemblyLocation, FileName);

        // Keep "no output" distinct from a nonempty response containing no valid records.
        // Steam adds the client itself only when the list command produced output.
        internal bool TryQuery(out IEnumerable<Dictionary<string, string>> records)
        {
            records = [];
            if (!File.Exists(ExecutablePath)) return false;
            var output = ReadOutput(Query);
            if (string.IsNullOrEmpty(output) ||
                (this == WindowsUpdate && output.TrimStart().StartsWith("Error", StringComparison.OrdinalIgnoreCase)))
                return false;

            records = ParseRecords(output);
            return true;
        }

        // The location probe also fails when Steam is not installed. Listing games is a required query.
        internal static string ProbeSteamLocation() =>
            File.Exists(Steam.ExecutablePath) ? Steam.ReadOutput("steam", optionalProbe: true) : null;

        private string ReadOutput(string args, bool optionalProbe = false)
        {
            var filename = ExecutablePath;
            using (var process = Process.Start(new ProcessStartInfo(filename, args)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.Unicode
            }))
            {
                var sw = Stopwatch.StartNew();
                if (process == null) throw new IOException($"Could not start {Path.GetFileName(filename)}.");
                var output = process.StandardOutput.ReadToEnd();
                // Closing stdout can precede process exit. Drain it before waiting to avoid a full pipe.
                process.WaitForExit();
                Trace.WriteLine($"[Performance] Running command {filename} {args} took {sw.ElapsedMilliseconds}ms");
                return CheckOutput(filename, process.ExitCode, output, optionalProbe);
            }
        }

        internal static string CheckOutput(string filename, int exitCode, string output, bool optionalProbe = false)
        {
            if (exitCode == 0) return output;
            if (optionalProbe) return null;
            // The discovery coordinator reports this failure and continues with the other sources.
            throw new IOException($"{Path.GetFileName(filename)} exited with code 0x{exitCode:X8}.");
        }

        internal static IEnumerable<Dictionary<string, string>> ParseRecords(string output)
        {
            // Blank lines separate records. Only the first colon separates the key from its value.
            // Walk each line once, including the final record without a trailing blank line.
            Dictionary<string, string> fields = null;
            foreach (var line in output.SplitNewlines(StringSplitOptions.None))
            {
                if (line.Length == 0)
                {
                    if (fields != null) yield return fields;
                    fields = null;
                    continue;
                }

                fields ??= new Dictionary<string, string>();
                var separator = line.IndexOf(':');
                if (separator >= 0)
                    fields.Add(line[..separator].Trim(), line[(separator + 1)..].Trim());
            }
            if (fields != null) yield return fields;
        }
    }
}
