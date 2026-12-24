/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Uninstaller;

namespace Bcu.CommandLine;

internal static class Program
{
    private static int Main(string[] args)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        var options = Options.Parse(args, Console.IsInputRedirected);
        if (options == null)
        {
            Console.Error.WriteLine(Messages.Invalid);
            Console.Error.WriteLine(Messages.Help);
            return 87;
        }
        if (options.Format != OutputFormat.Default || Console.IsOutputRedirected)
            Console.OutputEncoding = new UTF8Encoding(false);
        if (options.Format != OutputFormat.Default) Console.SetOut(Console.Error);
        if (options.Action == Command.Help)
        {
            Console.WriteLine(Messages.Help);
            return 0;
        }

        try
        {
            if (options.Action == Command.Uninstall) return UninstallCommand.Run(options);
            var inventory = QueryApps(options);
            if (!inventory.Complete)
            {
                Console.Error.WriteLine(Messages.Incomplete);
                return 13;
            }
            if (options.Action == Command.Export)
            {
                if (options.Format == OutputFormat.Json)
                    ApplicationEntrySerializer.SerializeApplicationEntriesToJson(options.File!, inventory.Entries);
                else
                    ApplicationEntrySerializer.SerializeApplicationEntries(options.File!, inventory.Entries);
                Console.WriteLine(Messages.Exported, options.File);
            }
            else ListApplications(inventory.Entries, options.Format);
            return 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or
            ArgumentException or InvalidOperationException or NotSupportedException or System.ComponentModel.Win32Exception or
            System.Runtime.InteropServices.COMException or InvalidDataException or System.Xml.XmlException or AggregateException)
        {
            Console.Error.WriteLine(Messages.Failed);
            Console.Error.WriteLine(ex.Message);
            return 13;
        }
    }

    private static void ListApplications(IReadOnlyList<ApplicationUninstallerEntry> apps, OutputFormat format)
    {
        if (format != OutputFormat.Default)
        {
            using var output = Console.OpenStandardOutput();
            if (format == OutputFormat.Json) ApplicationEntrySerializer.WriteJson(output, apps);
            else ApplicationEntrySerializer.WriteXml(output, apps);
            output.Write("\r\n"u8);
            return;
        }

        Console.WriteLine(Messages.Heading, Messages.Name, Messages.Version, Messages.Source);
        Console.WriteLine(new string('-', 104));
        foreach (var entry in apps)
            Console.WriteLine(Messages.Heading, Column(entry.DisplayNameTrimmed, 40),
                Column(entry.DisplayVersion, 20), Column(entry.WebsiteText, 40));

        static string Column(string? text, int width) => text == null ? string.Empty :
            text.Length <= width ? text : text[..width];
    }

    internal static int UninstallResult(IEnumerable<BulkUninstallEntry> entries)
    {
        var status = entries.Select(x => x.CurrentStatus).ToArray();
        if (status.Any(x => x is not (UninstallStatus.Completed or UninstallStatus.Unconfirmed or UninstallStatus.Skipped)))
            return 13;
        if (status.Contains(UninstallStatus.Unconfirmed)) return 14;
        return status.Contains(UninstallStatus.Skipped) ? 1223 : 0;
    }

    internal static InventorySnapshot QueryApps(Options options)
    {
        var started = Stopwatch.GetTimestamp();
        var lastStage = 0;
        var discoveryOptions = new ApplicationDiscoveryOptions
        {
            MeasureMissingSizes = options.MeasureSizes,
            LoadIcons = false,
            AutoDetectCustomProgramFiles = true,
            ReportRuleTiming = options.Verbose ? static (name, count, time) =>
                Console.Error.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"BCU rule {name} {count} calls {time.TotalMilliseconds:F1} worker-ms")) : null,
            GenerateQuietCommands = options.Quiet
        };

        Console.WriteLine(Messages.Finding);
        string? previousMain = null;

        void Progress(ListGenerationProgress report)
        {
            if (options.Verbose && lastStage != report.CurrentCount)
            {
                lastStage = report.CurrentCount;
                Console.Error.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"BCU stage {lastStage} of {report.TotalCount} at {Stopwatch.GetElapsedTime(started).TotalMilliseconds:F1} ms"));
            }
            if (options.Quiet || options.Unattended) return;
            if (previousMain != report.Message)
            {
                previousMain = report.Message;
                Console.WriteLine(report.Message);
            }
            if (options.Verbose && !string.IsNullOrEmpty(report.Inner?.Message))
                Console.WriteLine("-> " + report.Inner.Message);
        }

        var result = InventorySnapshot.Discover(discoveryOptions,
            AppContext.BaseDirectory,
            warn => ApplicationUninstallerFactory.GetUninstallerEntries(Progress, discoveryOptions, warn));
        foreach (var warning in result.Warnings) Console.Error.WriteLine(warning);
        Console.WriteLine(Messages.Found, result.Entries.Count);
        return result;
    }
}
