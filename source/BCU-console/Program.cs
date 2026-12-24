/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Factory.InfoAdders;
using UninstallTools.Junk;
using UninstallTools.Junk.Confidence;
using UninstallTools.Junk.Containers;
using UninstallTools.Lists;
using UninstallTools.Uninstaller;

namespace BCU_console
{
    internal static class Program
    {
        private static void ShowHelp()
        {
            Console.WriteLine(@"BCU-console [help | /?] - Show help (this screen)

BCU-console uninstall [drive:][path]filename [/Q] [/U] [/V] [/N] [/J=<Level>] - Uninstall applications.
 [drive:][path]	– Specifies drive and directory of the uninstall list.
 filename       – Specifies filename of the .bcul uninstall list that contains information about
                  what applications to uninstall.

BCU-console export [drive:][path]filename [/Q] [/U] [/V] [--measure-sizes] [/F=<Format>] - Export installed application data to a file.
 [drive:][path]	– Specifies drive and directory to where the export should be saved.
 filename       – Specifies filename of the file to save the exported application information to
                  (xml by default, json when /F=json is passed).

BCU-console list [/Q] [/U] [/V] [--measure-sizes] [/F=<Format>] - Display a list of installed applications.

Switches:
 /Q             - Use quiet uninstallers wherever possible (by default only use loud).
 /U             - Unattended mode (do not ask user for confirmation). WARNING: ONLY USE AFTER
                  THOROUGH TESTING. UNINSTALL LISTS SHOULD BE AS SPECIFIC AS POSSIBLE TO AVOID
                  FALSE POSITIVES. THERE ARE NO WARRANTIES, USE WITH CAUTION.
 /J=<Level>     - Attempt to clean up leftover ""junk"" (Registry entries and files/folders) after
                  uninstall. If no level is passed then defaults to ""VeryGood"". ***WARNING***: USE
                  EXTREME CAUTION WHEN CHOOSING ANY LEVEL BELOW VeryGood. THERE ARE NO WARRANTIES.
                  Valid levels are: VeryGood, Good, Questionable, Bad, Unknown
 /V             - Include scan timings. With /U, progress omits individual application names.
 /N             - Dry run (preview) mode. Runs the uninstall task in simulation mode to show which
                  applications would be uninstalled and, when combined with /J, which junk items
                  would be removed, without uninstalling or deleting anything. ""--dry-run"" is
                  also accepted.
 --measure-sizes - For list and export, walk program directories to fill missing size estimates.
                  The default uses available estimates without traversing the installed files.
 /F=<Format>    - Output format, valid formats are ""json"" and ""xml"" (the default is a plaintext
                  table for list and an xml file for export). ""--format=<Format>"" is also accepted.
                  When this switch is used all progress messages are written to standard error, so
                  that standard output of ""list"" contains only the serialized document.

Return codes:
 0	- The operation completed successfully.
 1	- Invalid arguments, or a dry run matched no applications.
 13	- An uninstall failed or an incomplete scan prevented cleanup.
 14	- At least one uninstall could not be confirmed.
 1223	- The operation was canceled by the user.");
        }






        private static void WaitForKeyIfStandalone()
        {
            if (Console.IsInputRedirected || !LaunchedStandalone())
                return;

            Console.WriteLine();
            Console.WriteLine(@"Press any key to exit...");
            Console.ReadKey(true);
        }

        private static bool LaunchedStandalone()
        {


            try
            {
                var processIds = new uint[2];
                var count = GetConsoleProcessList(processIds, (uint)processIds.Length);

                return count == 1;
            }
            catch (DllNotFoundException)
            {
                return false;
            }
            catch (EntryPointNotFoundException)
            {
                return false;
            }
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint GetConsoleProcessList(uint[] lpdwProcessList, uint dwProcessCount);

        private static TextWriter _dataOutput;
      
        private static int Main(string[] args)
        {
            Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
            Thread.CurrentThread.CurrentUICulture = CultureInfo.InvariantCulture;

            var isMachineReadable = GetFormatArgument(args) != null;

            if (isMachineReadable || Console.IsOutputRedirected)
                Console.OutputEncoding = new UTF8Encoding(false);

            _dataOutput = Console.Out;
            if (isMachineReadable)
                Console.SetOut(Console.Error);

            var info = Assembly.GetExecutingAssembly();
            Console.WriteLine(info.FullName);
            Console.WriteLine();

            if (args.Length == 0 || args.Any(x =>
                    x.Equals("help", StringComparison.OrdinalIgnoreCase) ||
                    x.Equals("/?", StringComparison.OrdinalIgnoreCase)))
            {
                ShowHelp();
                WaitForKeyIfStandalone();
                return 0;
            }

            try
            {
                switch (args[0].Normalize().ToLowerInvariant())
                {
                    case "uninstall":
                        return ProcessUninstallCommand(args.Skip(1).ToArray());
                    case "list":
                        return ProcessListCommand(args.Skip(1).ToArray());
                    case "export":
                        return ProcessExportCommand(args.Skip(1).ToArray());
                    default:
                        Console.WriteLine($"Invalid command \"{args[0]}\"\n");
                        ShowHelp();
                        return 1;
                }
            }
            catch (SystemException ex)
            {
                Console.WriteLine(@"Encountered an unexpected error!");
                Console.WriteLine(ex);
                return 13;
            }
        }

        private static int ProcessListCommand(string[] args)
        {
            var isVerbose = args.Any(x => x.Equals("/V", StringComparison.OrdinalIgnoreCase));
            var isQuiet = args.Any(x => x.Equals("/Q", StringComparison.OrdinalIgnoreCase));
            var isUnattended = args.Any(x => x.Equals("/U", StringComparison.OrdinalIgnoreCase));

            var measure = args.Contains("--measure-sizes", StringComparer.OrdinalIgnoreCase);
            var format = GetFormatArgument(args);
            if (format != null && !IsSupportedFormat(format))
                return ShowInvalidSyntaxError($"Unsupported format \"{format}\", valid formats are \"json\" and \"xml\"");

            var apps = QueryApps(isQuiet, isUnattended, isVerbose, measure).Entries.ToList();

            if (format != null)
            {
                if (format.Equals("json", StringComparison.OrdinalIgnoreCase))
                {
                    using var output = Console.OpenStandardOutput();
                    ApplicationEntrySerializer.WriteJson(output, apps);
                    output.Write("\r\n"u8);
                }
                else _dataOutput.WriteLine(ApplicationEntrySerializer.SerializeApplicationEntriesToXml(apps));
                return 0;
            }

            Console.WriteLine($@"{"Display Name",-40}  {"Version",-20}  {"Source",-40}");
            Console.WriteLine(new string('-', 104));

            foreach (var entry in apps)
            {
                var displayName = entry.DisplayNameTrimmed;
                if (displayName.Length > 40)
                {
                    displayName = displayName.Substring(0, 40);
                }

                var version = entry.DisplayVersion ?? string.Empty;
                if (version.Length > 20)
                {
                    version = version.Substring(0, 20);
                }

                var source = entry.WebsiteText ?? string.Empty;
                if (source.Length > 40)
                {
                    source = source.Substring(0, 40);
                }

                Console.WriteLine($@"{displayName,-40}  {version,-20}  {source,-40}");
            }
            return 0;
        }

        private static int ProcessExportCommand(string[] args)
        {
            var isVerbose = args.Any(x => x.Equals("/V", StringComparison.OrdinalIgnoreCase));
            var isQuiet = args.Any(x => x.Equals("/Q", StringComparison.OrdinalIgnoreCase));
            var isUnattended = args.Any(x => x.Equals("/U", StringComparison.OrdinalIgnoreCase));

            var measure = args.Contains("--measure-sizes", StringComparer.OrdinalIgnoreCase);
            var format = GetFormatArgument(args);
            if (format != null && !IsSupportedFormat(format))
                return ShowInvalidSyntaxError($"Unsupported format \"{format}\", valid formats are \"json\" and \"xml\"");

            args = args.Where(x => !x.StartsWith("/", StringComparison.Ordinal) &&
                                   !x.StartsWith("--", StringComparison.Ordinal)).ToArray();
            if (args.Length != 1)
                return ShowInvalidSyntaxError("Missing export filename or invalid arguments");

            Console.WriteLine($@"Starting export to {args[0]}");
            var apps = QueryApps(isQuiet, isUnattended, isVerbose, measure).Entries.ToList();

            Console.WriteLine(@"Exporting data...");
            if (format != null && format.Equals("json", StringComparison.OrdinalIgnoreCase))
                ApplicationEntrySerializer.SerializeApplicationEntriesToJson(args[0], apps);
            else
                ApplicationEntrySerializer.SerializeApplicationEntries(args[0], apps);
            Console.WriteLine(@"Success!");
            return 0;
        }

        private static int ProcessUninstallCommand(string[] args)
        {
            if (args.Length < 1)
                return ShowInvalidSyntaxError("Missing path argument");

            if (!File.Exists(args[0]))
                return ShowInvalidSyntaxError("Invalid path or missing list file");

            UninstallList list;
            try
            {
                list = UninstallList.ReadFromFile(args[0]);
                if (!list.CanUninstall)
                    throw new InvalidDataException("At least one valid, enabled include rule is required.");
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException or System.Security.SecurityException)
            {
                return ShowInvalidSyntaxError(
                    $"Invalid or damaged uninstall list file - \"{args[0]}\"\nError: {ex.Message}\n");
            }

            var isVerbose = args.Any(x => x.Equals("/V", StringComparison.OrdinalIgnoreCase));
            var isQuiet = args.Any(x => x.Equals("/Q", StringComparison.OrdinalIgnoreCase));
            var isUnattended = args.Any(x => x.Equals("/U", StringComparison.OrdinalIgnoreCase));
            var isDryRun = args.Any(x => x.Equals("/N", StringComparison.OrdinalIgnoreCase) ||
                                         x.Equals("--dry-run", StringComparison.OrdinalIgnoreCase));

            string junkArg = args.Where(a => a.Equals("/J", StringComparison.OrdinalIgnoreCase) || a.StartsWith("/J=", StringComparison.OrdinalIgnoreCase)).FirstOrDefault() ?? string.Empty;
            ConfidenceLevel? junkConfidenceLevel = null;
            if (!string.IsNullOrEmpty(junkArg)) {
                string[] junkSplit = junkArg.Split('=', 2);
                junkConfidenceLevel = ConfidenceLevel.VeryGood;
                if (junkSplit.Length == 2) {
                    if (!Enum.TryParse(junkSplit[1], out ConfidenceLevel parsedJunkConfidenceLevel) || !Enum.IsDefined(parsedJunkConfidenceLevel)) {
                        Console.WriteLine($"An invalid junk confidence level was passed: {junkSplit[1]}");
                        ShowHelp();
                        return 1;
                    }
                    junkConfidenceLevel = parsedJunkConfidenceLevel;
                }
            }
            if (isUnattended && !isDryRun)
                Console.WriteLine(@"WARNING: Running in unattended mode. To abort press Ctrl+C or close the window.");

            return RunUninstall(list, isQuiet, isUnattended, isVerbose, isDryRun, junkConfidenceLevel);
        }

        private static int RunUninstall(UninstallList list, bool isQuiet, bool isUnattended, bool isVerbose, bool isDryRun, ConfidenceLevel? junkConfidenceLevel = null)
        {
            if (isDryRun)
                Console.WriteLine(@"DRY RUN: Nothing will be uninstalled and no files or registry entries will be deleted.");

            Console.WriteLine(@"Starting bulk uninstall...");
            var inventory = QueryApps(isQuiet, isUnattended, isVerbose);
            if (junkConfidenceLevel != null && !inventory.Complete)
            {
                Console.Error.WriteLine("Inventory incomplete. Uninstall with cleanup was not started.");
                return 13;
            }
            var apps = inventory.Entries.Where(a => list.TestEntry(a) == true).OrderBy(x => x.DisplayName).ToList();
            if (!list.CanUninstall)
            {
                Console.Error.WriteLine("A filter failed while matching applications. No changes were made.");
                return 1;
            }

            if (apps.Count == 0)
            {
                Console.WriteLine(@"No applications matched the supplied uninstall list.");
                return !inventory.Complete ? 13 : isDryRun ? 1 : 0;
            }

            Console.WriteLine(@"{0} application(s) were matched by the list: {1}", apps.Count,
                          string.Join("; ", apps.Select(x => x.DisplayName)));

            if (!isDryRun)
                Console.WriteLine(@"These applications will now be uninstalled PERMANENTLY.");

            if (!isUnattended && !isDryRun)
            {
                Console.WriteLine(@"Do you want to continue? [Y]es/[N]o");
                if (Console.ReadKey(true).Key != ConsoleKey.Y)
                    return CancelledByUser();
            }

            if (!inventory.CanRemoveFolders(apps))
            {
                Console.Error.WriteLine("Folder removal requires a complete inventory and an exclusive application directory.");
                return 13;
            }

            Console.WriteLine(@"Setting-up for the uninstall task...");
            var targets = apps.Select(a => new BulkUninstallEntry(a, isQuiet && a.QuietUninstallPossible,
                a.IsProtected ? UninstallStatus.Protected : UninstallStatus.Waiting)).ToList();
            using var task = UninstallManager.CreateBulkUninstallTask(targets,
                new BulkUninstallConfiguration(isQuiet, isDryRun, RetryFailedQuiet: true));
            using var done = new ManualResetEventSlim();
            task.OnStatusChanged += (sender, args) =>
            {
                ClearCurrentConsoleLine();

                var running = task.AllUninstallersList.Count(x => x.IsRunning);
                var waiting = task.AllUninstallersList.Count(x => x.CurrentStatus == UninstallStatus.Waiting);
                var finished = task.AllUninstallersList.Count(x => x.Finished);
                var errors = task.AllUninstallersList.Count(x => x.CurrentStatus == UninstallStatus.Failed ||
                    x.CurrentStatus == UninstallStatus.Invalid);
                Console.Write("Running: {0}, Waiting: {1}, Finished: {2}, Failed: {3}",
                    running, waiting, finished, errors);

                if (task.Finished)
                {
                    Console.WriteLine();
                    Console.WriteLine(@"Uninstall task Finished.");

                    foreach (var error in task.AllUninstallersList.Where(x =>
                        x.CurrentStatus != UninstallStatus.Completed && x.CurrentError != null))
                        Console.WriteLine($@"Error: {error.UninstallerEntry.DisplayName} - {error.CurrentError.Message}");
                    done.Set();
                }
            };
            task.Start();

            done.Wait();
            var result = UninstallResult(task.AllUninstallersList);
            if (result == 14)
                Console.Error.WriteLine("Some uninstall requests could not be confirmed. Check the application or its official client.");
            if (result == 13)
                Console.Error.WriteLine("Some applications were not removed.");

            if (junkConfidenceLevel is not null) {
                if (!isDryRun && (isUnattended || Console.IsInputRedirected))
                {
                    Console.Error.WriteLine("Junk cleanup requires interactive confirmation and was not performed.");
                    return result == 0 ? 1 : result;
                }
                var cleanupApps = task.AllUninstallersList.Where(x => (isDryRun && !x.UninstallerEntry.IsProtected) ||
                    (x.CurrentStatus == UninstallStatus.Completed &&
                     x.UninstallerEntry.UninstallerKind is not (UninstallerType.Steam or UninstallerType.Oculus)))
                    .Select(x => x.UninstallerEntry).ToList();
                var vendorApps = task.AllUninstallersList.Where(x =>
                    (x.CurrentStatus is UninstallStatus.Unconfirmed or UninstallStatus.Completed) &&
                    (x.UninstallerEntry.UninstallerKind is UninstallerType.Steam or UninstallerType.Oculus)).ToList();
                if (!isDryRun && vendorApps.Count > 0)
                {
                    Console.WriteLine("BCU cannot verify these games were uninstalled in the official client:");
                    vendorApps.ForEach(x => Console.WriteLine("  " + x.UninstallerEntry.DisplayName));
                    Console.WriteLine("Have you finished uninstalling them there and want to review possible leftovers? [Y]es/[N]o");
                    if (Console.ReadKey(true).Key == ConsoleKey.Y)
                        cleanupApps.AddRange(vendorApps.Select(x => x.UninstallerEntry));
                }
                if (cleanupApps.Count == 0) return result;
                Console.WriteLine($"Starting junk cleanup with a minimum confidence level of {junkConfidenceLevel}");
                if (isDryRun)
                    Console.WriteLine(@"Note: Applications are still installed. Results may differ after uninstall.");
                else
                    inventory = QueryApps(isQuiet, isUnattended, isVerbose);

                if (!inventory.CanClean)
                {
                    Console.Error.WriteLine("No complete inventory is available. Cleanup was not performed.");
                    return 13;
                }

                var review = new CleanupReview(inventory, warn => JunkManager.FindJunk(cleanupApps,
                    inventory.Entries.ToList(), _ => { }, UninstallToolsGlobalConfig.CaptureProgramFileRoots(inventory.CustomProgramFiles), warn));
                var selected = review.Candidates.Where(j => j.Confidence.Level >= junkConfidenceLevel).ToList();
                foreach (var warning in review.Warnings) Console.Error.WriteLine(warning);
                if (!review.CanDelete(inventory) || CleanupSelection.HasConflict(review.Candidates, selected))
                {
                    Console.Error.WriteLine("Incomplete scan or a selected parent contains an excluded item. No cleanup was performed.");
                    return 13;
                }

                if (selected.Count == 0)
                    Console.WriteLine("No matching leftovers found.");
                else
                {
                    Console.WriteLine(isDryRun ? "The following junk items match the preview:" :
                        "The following junk items will be removed. File items are sent to the Windows Recycle Bin:");
                    selected.ForEach(Console.WriteLine);
                    if (!isDryRun)
                    {
                        Console.WriteLine(@"Do you want to continue? [Y]es/[N]o");
                        if (Console.ReadKey(true).Key != ConsoleKey.Y) return CancelledByUser();
                        if (!review.TryBeginRemoval(inventory, selected, () => { })) return 13;
                        foreach (var action in review.Actions) review.Process(action);
                    }
                }
            }

            if (isDryRun)
                Console.WriteLine(@"Dry run finished. No changes were made.");
            return result;
        }

        internal static int UninstallResult(IEnumerable<BulkUninstallEntry> entries)
        {
            var status = entries.Select(x => x.CurrentStatus).ToArray();
            if (status.Any(x => x is not (UninstallStatus.Completed or UninstallStatus.Unconfirmed or UninstallStatus.Skipped)))
                return 13;
            if (status.Contains(UninstallStatus.Unconfirmed)) return 14;
            return status.Contains(UninstallStatus.Skipped) ? 1223 : 0;
        }

        public static void ClearCurrentConsoleLine()
        {
            if (Console.IsOutputRedirected)
            {
                Console.WriteLine();
                return;
            }

            var currentLineCursor = Console.CursorTop;
            Console.SetCursorPosition(0, Console.CursorTop);
            Console.Write(new string(' ', Console.WindowWidth));
            Console.SetCursorPosition(0, currentLineCursor);
        }

        private static int CancelledByUser()
        {
            Console.WriteLine(@"Operation cancelled by the user.");
            return 1223;
        }

        private static InventorySnapshot QueryApps(bool isQuiet, bool isUnattended, bool isVerbose, bool measureSizes = false)
        {
            var started = Stopwatch.GetTimestamp();
            var lastStage = 0;
            var discoveryOptions = new ApplicationDiscoveryOptions
            {
                MeasureMissingSizes = measureSizes,
                AutoDetectCustomProgramFiles = true,
                CustomNotes = new CustomNotesManager(Path.Combine(
                    Path.GetDirectoryName(typeof(ApplicationUninstallerEntry).Assembly.Location), "CustomNotes.xml")),
                ReportRuleTiming = isVerbose ? static (name, count, time) =>
                    Console.Error.WriteLine(string.Create(CultureInfo.InvariantCulture,
                        $"BCU rule {name} {count} calls {time.TotalMilliseconds:F1} worker-ms")) : null,
                GenerateQuietCommands = isQuiet
            };

            Console.WriteLine(@"Looking for applications...");
            string previousMain = null;

            void Progress(ListGenerationProgress report)
            {
                if (isVerbose && lastStage != report.CurrentCount)
                {
                    lastStage = report.CurrentCount;
                    Console.Error.WriteLine(string.Create(CultureInfo.InvariantCulture,
                        $"BCU stage {lastStage} of {report.TotalCount} at {Stopwatch.GetElapsedTime(started).TotalMilliseconds:F1} ms"));
                }
                if (isQuiet || isUnattended) return;
                if (previousMain != report.Message)
                {
                    previousMain = report.Message;
                    Console.WriteLine(report.Message);
                }
                if (isVerbose && !string.IsNullOrEmpty(report.Inner?.Message))
                    Console.WriteLine("-> " + report.Inner.Message);
            }

            var result = InventorySnapshot.Discover(discoveryOptions,
                Path.GetDirectoryName(typeof(ApplicationUninstallerEntry).Assembly.Location),
                warn => ApplicationUninstallerFactory.GetUninstallerEntries(Progress, discoveryOptions, warn));
            foreach (var warning in result.Warnings) Console.Error.WriteLine(warning);
            Console.WriteLine("Found {0} applications.", result.Entries.Count);
            return result;
        }

        private static int ShowInvalidSyntaxError(string message)
        {
            Console.WriteLine("Invalid command syntax. " + message);
            return 87;
        }

        private static string GetFormatArgument(string[] args)
        {
            foreach (var arg in args)
            {
                if (arg.StartsWith("/F=", StringComparison.OrdinalIgnoreCase))
                    return arg.Substring("/F=".Length);
                if (arg.StartsWith("--format=", StringComparison.OrdinalIgnoreCase))
                    return arg.Substring("--format=".Length);
            }
            return null;
        }

        private static bool IsSupportedFormat(string format)
        {
            return format.Equals("json", StringComparison.OrdinalIgnoreCase) ||
                   format.Equals("xml", StringComparison.OrdinalIgnoreCase);
        }
    }
}
