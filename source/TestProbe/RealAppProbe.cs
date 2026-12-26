using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using Klocman;
using Klocman.Tools;
using Klocman.WindowsInstaller;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Junk;
using UninstallTools.Junk.Containers;
using UninstallTools.Junk.Finders;
using UninstallTools.Startup;

namespace BulkCrapUninstallerTests;

internal static class RealAppProbe
{
    internal static int Run(string registration, string script)
    {
        if (!OperatingSystem.IsWindows() || Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true" ||
            Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") != "github-hosted") return 2;

        script = Path.GetFullPath(script);
        var directory = Path.GetDirectoryName(script)!;
        var output = Path.Combine(directory, "probe.json");
        var report = new JsonObject
        {
            ["interactive"] = Environment.UserInteractive, ["verified"] = false, ["error"] = null
        };
        void Save()
        {
            File.WriteAllText(output, report.ToJsonString());
            var summary = new JsonObject();
            foreach (var field in new[] { "name", "displayNameTrimmed", "version", "publisher", "installLocation",
                         "interactive", "verified", "capturedDefaults", "error" })
                summary[field] = report[field]?.DeepClone();
            summary["startupWarningCount"] = report["startupWarnings"]?.AsArray().Count ?? 0;
            foreach (var phase in new[] { "targeted", "cacheOnly", "deep", "final" })
            {
                if (report[phase] is not JsonObject scan) continue;
                var items = scan["items"]!.AsArray();
                var warnings = scan["warnings"]!.AsArray();
                var samples = new JsonArray();
                foreach (var warning in warnings.Take(2))
                {
                    var message = warning!.GetValue<string>();
                    samples.Add(message[..Math.Min(message.Length, 150)]);
                }
                summary[phase] = new JsonObject
                {
                    ["elapsedMs"] = scan["elapsedMs"]?.DeepClone(), ["candidates"] = items.Count,
                    ["automatic"] = items.Count(item => item!["automatic"]!.GetValue<bool>()),
                    ["selected"] = scan["selected"]?.DeepClone(),
                    ["removed"] = items.Count(item => item!["removed"]!.GetValue<bool>()),
                    ["errors"] = items.Count(item => item!["error"] != null),
                    ["warningCount"] = warnings.Count, ["warnings"] = samples
                };
            }
            File.WriteAllText(Path.Combine(directory, "probe-summary.json"), summary.ToJsonString());
        }

        try
        {
            var allow = JsonNode.Parse(File.ReadAllText(Path.Combine(directory, "allow.json")))!.AsObject();
            var before = Inventory();
            var target = before.Single(entry =>
                string.Equals(entry.RegistryPath, registration, StringComparison.OrdinalIgnoreCase));
            if (target.IsProtected || !target.IsRegistered || !RegistryRemoval.IsRegistration(registration))
                throw new InvalidDataException("The test registration is not an eligible installed product.");

            report["name"] = target.DisplayName;
            report["displayNameTrimmed"] = target.DisplayNameTrimmed;
            report["publisher"] = target.Publisher;
            report["version"] = target.DisplayVersion;
            report["installLocation"] = target.ConfirmedInstallLocation;
            var startupWarnings = new JsonArray();
            report["startupWarnings"] = startupWarnings;
            var startup = StartupManager.GetAllStartupItems(StartupManager.CreateDefaultSources(),
                error => startupWarnings.Add(error.Message));
            StartupManager.AssignStartupEntries(before, startup, UninstallToolsGlobalConfig.StockProgramFiles);
            new TargetedReferences().CaptureInstallerLinks(target);
            UninstallTools.Junk.Finders.Drive.FactoryFile.Capture(target);
            report["capturedDefaults"] = target.FactoryFiles.Count;
            Save();
            Console.WriteLine($"REALAPP {target.DisplayName} {target.DisplayVersion} | calling publisher uninstall.");
            void RunStage(string stage)
            {
                using var process = Process.Start(new ProcessStartInfo("pwsh.exe")
                {
                    WorkingDirectory = directory, UseShellExecute = false,
                    ArgumentList = { "-NoProfile", "-File", script, "-Stage", stage }
                }) ?? throw new IOException($"Could not start the {stage} script.");
                if (!process.WaitForExit(240000)) throw new TimeoutException($"The {stage} script did not finish.");
                if (process.ExitCode != 0) throw new IOException($"{stage} script exited with {process.ExitCode}.");
            }

            RunStage("Remove");
            if (!RemovalPolicy.RegistrationRemoved(target))
                throw new InvalidDataException("The original product registration is still present or unverifiable.");
            report["verified"] = true;
            Save();

            void Check(string phase, JunkSearchMode mode, bool applyDefaults = false, bool includeProfileData = false)
            {
                var remaining = Inventory();
                var inventory = new InventorySnapshot(remaining, true);
                var timer = Stopwatch.StartNew();
                var review = new CleanupReview(inventory, error => JunkManager.FindJunk([target], remaining,
                    _ => { }, UninstallToolsGlobalConfig.StockProgramFiles, error, mode, includeProfileData), afterUninstall: true);
                var warnings = new JsonArray();
                foreach (var warning in review.Warnings) warnings.Add(warning.Message);
                var items = new JsonArray();
                var result = new JsonObject
                {
                    ["elapsedMs"] = timer.ElapsedMilliseconds, ["warnings"] = warnings, ["items"] = items
                };
                report[phase] = result;
                var automatic = new HashSet<IJunkResult>(review.AutomaticItems, ReferenceEqualityComparer.Instance);
                var selected = new Dictionary<IJunkResult, JsonObject>(ReferenceEqualityComparer.Instance);
                foreach (var item in review.Candidates)
                {
                    var data = Inspect(item, allow);
                    data["automatic"] = automatic.Contains(item);
                    items.Add(data);
                    if (!applyDefaults || !automatic.Contains(item)) continue;
                    if (data["allowed"]!.GetValue<bool>() && data["error"] == null && item.Application == target)
                        selected.Add(item, data);
                    else
                        warnings.Add($"Automatic item excluded by the test boundary: {item.GetDisplayName()}");
                }
                result["selected"] = selected.Count;
                Save();
                Console.WriteLine($"REALAPP {phase} candidates={items.Count} selected={selected.Count} warnings={warnings.Count}");
                if (selected.Count == 0) return;
                if (!review.TryBeginRemoval(inventory, selected.Keys.ToArray(), () => { }))
                {
                    warnings.Add("The review rejected this selection.");
                    Save();
                    return;
                }

                foreach (var action in review.Actions)
                {
                    try { review.Process(action); }
                    catch (Exception error) when (ExternalFailure.Deployment(error) || error is OperationCanceledException)
                    {
                        selected[action]["error"] = error.Message;
                    }
                }
                foreach (var (item, data) in selected)
                {
                    data["removed"] = data["error"] == null && item switch
                    {
                        FileSystemJunk file => !Path.Exists(file.ReviewedPath),
                        RegistryKeyJunk key => !key.RegKeyExists(),
                        _ => false
                    };
                }
                Save();
                Console.WriteLine($"REALAPP {phase} actions={review.Actions.Count}");
            }

            Check("targeted", JunkSearchMode.Targeted);
            Check("cacheOnly", JunkSearchMode.Deep);
            Check("deep", JunkSearchMode.Deep, applyDefaults: true, includeProfileData: true);
            RunStage("Direct");
            Check("final", JunkSearchMode.Deep, includeProfileData: true);
            return 0;
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            report["error"] = error.Message;
            Save();
            throw;
        }
    }

    private static IList<ApplicationUninstallerEntry> Inventory()
    {
        var errors = new List<Exception>();
        var registry = new RegistryFactory(MsiProduct.EnumerateProducts(CancellationToken.None).ToArray());
        var apps = registry.GetUninstallerEntries(_ => { }, errors.Add);
        if (errors.Count != 0) throw new AggregateException(errors);
        return apps;
    }

    private static JsonObject Inspect(IJunkResult item, JsonObject allow)
    {
        var result = new JsonObject
        {
            ["path"] = item.GetDisplayName(),
            ["source"] = item.Source?.GetType().Name,
            ["kind"] = item switch
            {
                FileSystemJunk { Path: DirectoryInfo } => "folder",
                FileSystemJunk => "file",
                RegistryValueJunk => "value",
                RegistryKeyJunk => "key",
                _ => "startup"
            },
            ["direct"] = item.Confidence.HasDirectEvidence, ["bytes"] = 0, ["files"] = 0,
            ["allowed"] = false, ["removed"] = false, ["error"] = null
        };

        IEnumerable<string> Paths(string key) => allow[key]!.AsArray().OfType<JsonValue>()
            .Select(v => v.GetValue<string>()).Where(value => !string.IsNullOrWhiteSpace(value));

        if (item is RegistryKeyJunk key and not RegistryValueJunk)
            result["allowed"] = Paths("keys").Contains(key.FullRegKeyPath, StringComparer.OrdinalIgnoreCase);
        if (item is not FileSystemJunk file) return result;

        try
        {
            var path = Path.TrimEndingDirectorySeparator(file.ReviewedPath);
            var allowed = Paths("folders").Any(root => Path.IsPathFullyQualified(root) &&
                Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(root)) != null &&
                PathTools.IsFilesystemPathInsideBasePath(root, path, true)) ||
                file.Path is FileInfo && Paths("files").Contains(path, StringComparer.OrdinalIgnoreCase);
            if (FileSystemGuard.HasLink(path)) throw new IOException("A link cannot be measured or selected.");
            long bytes = 0;
            var files = 0;
            if (file.Path is DirectoryInfo directory)
            {
                foreach (var entry in directory.EnumerateFileSystemInfos("*", FileSystemGuard.ScanOptions(SearchOption.AllDirectories)))
                {
                    if (entry is not FileInfo leaf) continue;
                    bytes = checked(bytes + leaf.Length);
                    files++;
                }
            }
            else if (file.Path is FileInfo single)
            {
                bytes = single.Length;
                files = 1;
            }
            result["bytes"] = bytes;
            result["files"] = files;
            result["allowed"] = allowed;
        }
        catch (Exception error) when (ExternalFailure.Path(error))
        {
            result["error"] = error.Message;
        }
        return result;
    }
}
