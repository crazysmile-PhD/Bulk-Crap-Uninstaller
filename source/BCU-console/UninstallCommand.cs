#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Junk;
using UninstallTools.Junk.Confidence;
using UninstallTools.Lists;
using UninstallTools.Uninstaller;

namespace Bcu.CommandLine;

internal static class UninstallCommand
{
    internal static int Run(Options options)
    {
        UninstallList list;
        try { list = UninstallList.ReadFromFile(options.File!); }
        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException or
            ArgumentException or System.Security.SecurityException)
        {
            Console.Error.WriteLine(Messages.InvalidList);
            Console.Error.WriteLine(error.Message);
            return 87;
        }
        if (!list.CanUninstall)
        {
            Console.Error.WriteLine(Messages.InvalidList);
            return 87;
        }
        if (options.DryRun) Console.WriteLine(Messages.Preview);
        else if (options.Unattended) Console.WriteLine(Messages.Unattended);

        var inventory = Program.QueryApps(options);
        if (!inventory.Complete)
        {
            Console.Error.WriteLine(Messages.Incomplete);
            return 13;
        }
        var apps = inventory.Entries.Where(app => list.TestEntry(app) == true).OrderBy(app => app.DisplayName).ToList();
        if (!list.CanUninstall)
        {
            Console.Error.WriteLine(Messages.FilterFailed);
            return 1;
        }
        if (apps.Count == 0)
        {
            Console.WriteLine(Messages.NoMatches);
            return options.DryRun ? 1 : 0;
        }
        Console.WriteLine(Messages.Matched, apps.Count);
        foreach (var app in apps)
            Console.WriteLine(app.IsProtected ? $"{app.DisplayName} ({Messages.Protected})" : app.DisplayName);

        if (!inventory.CanRemoveFolders(apps))
        {
            Console.Error.WriteLine(Messages.UnsafeFolder);
            return 13;
        }

        // A preview never creates a worker or reaches an uninstall entry point.
        var targets = apps.Where(app => !app.IsProtected).ToList();
        if (targets.Count == 0) return 13;
        var result = targets.Count == apps.Count ? 0 : 13;
        if (!options.DryRun)
        {
            if (!options.Unattended && !Confirm(Messages.WillUninstall)) return Cancel();
            var entries = Execute(targets, options.Quiet);
            var exit = Program.UninstallResult(entries);
            if (exit == 14) Console.Error.WriteLine(Messages.Unconfirmed);
            if (exit == 13) Console.Error.WriteLine(Messages.FailedUninstall);
            if (result == 0) result = exit;
            if (!options.ReviewLeftovers) return result;
            targets = CleanupTargets(entries);
            if (targets.Count == 0) return result;
            inventory = Program.QueryApps(options);
        }

        if (options.ReviewLeftovers)
        {
            var exit = Review(inventory, targets, options.MinimumConfidence, options.DryRun);
            if (exit != 0) return exit;
        }
        if (options.DryRun) Console.WriteLine(Messages.PreviewDone);
        return result;
    }

    private static List<BulkUninstallEntry> Execute(List<ApplicationUninstallerEntry> apps, bool quiet)
    {
        Console.WriteLine(Messages.Starting);
        var targets = apps.ConvertAll(app => new BulkUninstallEntry(app, quiet && app.QuietUninstallPossible,
            UninstallStatus.Waiting));
        using var task = UninstallManager.CreateBulkUninstallTask(targets,
            new BulkUninstallConfiguration(quiet, false, RetryFailedQuiet: true));
        if (!Console.IsOutputRedirected)
            task.OnStatusChanged += (_, _) =>
            {
                var running = 0;
                var waiting = 0;
                var finished = 0;
                var failed = 0;
                foreach (var item in targets)
                {
                    if (item.IsRunning) running++;
                    if (item.CurrentStatus == UninstallStatus.Waiting) waiting++;
                    if (item.Finished) finished++;
                    if (item.CurrentStatus is UninstallStatus.Failed or UninstallStatus.Invalid) failed++;
                }
                Console.WriteLine(Messages.Progress, running, waiting, finished, failed);
            };
        task.RunToCompletion();
        foreach (var entry in targets)
            if (entry.CurrentStatus != UninstallStatus.Completed && entry.CurrentError is { } error)
                Console.Error.WriteLine(Messages.ErrorItem, entry.UninstallerEntry.DisplayName, error.Message);
        return targets;
    }

    private static List<ApplicationUninstallerEntry> CleanupTargets(List<BulkUninstallEntry> entries)
    {
        var targets = entries.Where(JunkManager.CanReviewCompleted).Select(item => item.UninstallerEntry).ToList();
        var vendor = entries.Where(JunkManager.RequiresVendorConfirmation).Select(item => item.UninstallerEntry).ToList();
        if (vendor.Count == 0) return targets;
        Console.WriteLine(Messages.Vendor);
        foreach (var app in vendor) Console.WriteLine(app.DisplayName);
        if (Confirm(Messages.ConfirmVendor)) targets.AddRange(vendor);
        return targets;
    }

    private static int Review(InventorySnapshot inventory, List<ApplicationUninstallerEntry> targets,
        ConfidenceLevel? minimum, bool preview)
    {
        if (!inventory.CanClean)
        {
            Console.Error.WriteLine(Messages.IncompleteCleanup);
            return 13;
        }
        if (preview) Console.WriteLine(Messages.PreviewCleanup);
        var review = new CleanupReview(inventory, warn => JunkManager.FindJunk(targets,
            inventory.Entries.ToList(), _ => { }, UninstallToolsGlobalConfig.CaptureProgramFileRoots(inventory.CustomProgramFiles), warn));
        var selected = minimum is { } level
            ? review.Candidates.Where(item => item.Confidence.Level >= level).ToList()
            : review.Candidates;
        foreach (var warning in review.Warnings) Console.Error.WriteLine(warning);
        if (!review.CanDelete(inventory) || CleanupSelection.HasConflict(review.Candidates, selected))
        {
            Console.Error.WriteLine(Messages.IncompleteCleanup);
            return 13;
        }
        if (selected.Count == 0)
        {
            Console.WriteLine(Messages.NoLeftovers);
            return 0;
        }
        Console.WriteLine(Messages.Leftovers);
        foreach (var item in selected) Console.WriteLine($"{item.Application?.DisplayName}  {item.GetDisplayName()}");
        if (preview) return 0;
        if (!Confirm(Messages.Remove)) return Cancel();
        if (!review.TryBeginRemoval(inventory, selected, () => { })) return 13;
        foreach (var action in review.Actions) review.Process(action);
        return 0;
    }

    private static bool Confirm(string message)
    {
        Console.WriteLine(message);
        return !Console.IsInputRedirected && Console.ReadKey(true).Key == ConsoleKey.Y;
    }

    private static int Cancel()
    {
        Console.WriteLine(Messages.Cancelled);
        return 1223;
    }
}
