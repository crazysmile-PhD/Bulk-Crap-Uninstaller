using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UninstallTools;
using UninstallTools.Uninstaller;

namespace BCU.Wpf.Services;

public sealed record UninstallResult(ApplicationUninstallerEntry Entry, UninstallStatus Status, string Error);

public sealed class UninstallService
{
    private readonly object _startGate = new();
    private bool _stopRequested;

    // Serializes a stop request with starting the next uninstaller.
    public void StopAfterCurrent()
    {
        lock (_startGate) _stopRequested = true;
    }

    public Task<IReadOnlyList<UninstallResult>> UninstallAsync(
        IReadOnlyList<ApplicationUninstallerEntry> entries, IProgress<string> progress,
        CancellationToken stopAfterCurrent = default, bool preferQuiet = false)
    {
        ArgumentNullException.ThrowIfNull(entries);
        lock (_startGate) _stopRequested = false;
        return Task.Run(async () =>
        {
            var results = new List<UninstallResult>(entries.Count);
            for (var index = 0; index < entries.Count; index++)
            {
                var entry = entries[index];
                if (entry == null) throw new ArgumentException("The selection contains an empty entry.", nameof(entries));
                bool stop;
                lock (_startGate) stop = _stopRequested || stopAfterCurrent.IsCancellationRequested;
                if (stop)
                {
                    results.Add(new UninstallResult(entry, UninstallStatus.Skipped, "Stopped before this item started."));
                    continue;
                }
                progress?.Report($"{index + 1}/{entries.Count}: {entry.DisplayName}");

                if (entry is DemoApplicationEntry)
                {
                    results.Add(new UninstallResult(entry, UninstallStatus.Skipped, "This example is fictional; no uninstaller was run."));
                    continue;
                }

                if (!entry.IsValid)
                {
                    results.Add(new UninstallResult(entry, UninstallStatus.Invalid, ""));
                    continue;
                }
                if (entry.IsProtected)
                {
                    results.Add(new UninstallResult(entry, UninstallStatus.Protected, ""));
                    continue;
                }
                if (entry.UninstallerKind == UninstallerType.SimpleDelete)
                {
                    results.Add(new UninstallResult(entry, UninstallStatus.Skipped,
                        "Folder deletion is not supported; no uninstaller was run."));
                    continue;
                }
                if (!entry.UninstallPossible)
                {
                    results.Add(new UninstallResult(entry, UninstallStatus.Invalid, "No interactive uninstaller is available."));
                    continue;
                }

                try
                {
                    var target = new BulkUninstallEntry(entry, preferQuiet && entry.QuietUninstallPossible, UninstallStatus.Waiting);
                    var config = new BulkUninstallConfiguration(false, preferQuiet, false, false, false,
                        new AutomationDaemonOptions { Enabled = false });
                    using var task = UninstallManager.CreateBulkUninstallTask(new[] { target }, config);
                    var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    task.OnStatusChanged += (_, _) =>
                    {
                        if (task.Finished) completion.TrySetResult();
                    };
                    lock (_startGate)
                    {
                        stop = _stopRequested || stopAfterCurrent.IsCancellationRequested;
                        if (!stop) task.Start();
                    }
                    if (stop)
                    {
                        results.Add(new UninstallResult(entry, UninstallStatus.Skipped, "Stopped before this item started."));
                        continue;
                    }
                    await completion.Task.ConfigureAwait(false);
                    results.Add(new UninstallResult(entry, target.CurrentStatus, target.CurrentError?.Message ?? ""));
                }
                catch (Exception error)
                {
                    results.Add(new UninstallResult(entry, UninstallStatus.Failed, error.Message));
                }
            }
            return (IReadOnlyList<UninstallResult>)results;
        });
    }
}
