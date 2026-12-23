/*
    Copyright (c) 2018 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Klocman.Extensions;

namespace UninstallTools.Factory
{
    internal static class FactoryTools
    {



        internal static string StartHelperAndReadOutput(string filename, string args, bool optionalProbe = false)
        {
            if (optionalProbe && !File.Exists(filename)) return null;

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
                return CheckHelperOutput(filename, process.ExitCode, output, optionalProbe);
            }
        }

        internal static string CheckHelperOutput(string filename, int exitCode, string output, bool optionalProbe = false)
        {
            if (exitCode == 0) return output;
            if (optionalProbe) return null;
            // The discovery coordinator reports this failure and continues with the other sources.
            throw new IOException($"{Path.GetFileName(filename)} exited with code 0x{exitCode:X8}.");
        }

        internal static IEnumerable<Dictionary<string, string>> ExtractAppDataSetsFromHelperOutput(string helperOutput)
        {
            ICollection<string> allParts = helperOutput.SplitNewlines(StringSplitOptions.None);
            while (allParts.Count > 0)
            {
                var singleAppParts = allParts.TakeWhile(x => !String.IsNullOrEmpty(x)).ToList();
                allParts = allParts.Skip(singleAppParts.Count + 1).ToList();

                if (!singleAppParts.Any())
                    continue;

                yield return singleAppParts.Where(x => x.Contains(':')).ToDictionary(
                    x => x.Substring(0, x.IndexOf(":", StringComparison.Ordinal)).Trim(),
                    x => x.Substring(x.IndexOf(":", StringComparison.Ordinal) + 1).Trim());
            }
        }

        internal static bool CheckIsValid(ApplicationUninstallerEntry target, IEnumerable<Guid> msiProducts)
        {
            if (string.IsNullOrEmpty(target.UninstallerFullFilename))
                return false;

            bool isPathRooted;
            try
            {
                isPathRooted = Path.IsPathRooted(target.UninstallerFullFilename);
            }
            catch (ArgumentException)
            {
                isPathRooted = false;
            }

            if (isPathRooted && File.Exists(target.UninstallerFullFilename))
                return true;

            if (target.UninstallerKind == UninstallerType.Msiexec)
                return msiProducts.Contains(target.BundleProviderKey);

            return !isPathRooted;
        }
    }
}