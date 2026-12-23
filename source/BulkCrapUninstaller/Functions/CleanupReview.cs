using System;
using System.Collections.Generic;
using System.Linq;
using BulkCrapUninstaller.Functions.ApplicationList;
using UninstallTools;
using UninstallTools.Junk.Containers;
using UninstallTools.Uninstaller;

namespace BulkCrapUninstaller.Functions;

// A review belongs to a particular discovery pass. Never reuse it after a change,
// including a failed or cancelled attempt that may have changed only some items.
internal sealed class CleanupReview
{
    private readonly InventorySnapshot _source;
    private readonly BatchCleanupHistory _attempted;
    private bool _consumed;

    internal CleanupReview(InventorySnapshot source, Func<Action<Exception>, IEnumerable<IJunkResult>> scan,
        BatchCleanupHistory attempted = null)
    {
        if (!source.CanClean) throw new InvalidOperationException("Cleanup requires a complete, nonempty inventory.");
        _source = source;
        _attempted = attempted;
        var warnings = new List<Exception>();
        Candidates = scan(warnings.Add).Where(x => attempted?.Contains(x) != true).ToList();
        Warnings = warnings;
    }

    internal IReadOnlyList<IJunkResult> Candidates { get; }
    internal IReadOnlyList<Exception> Warnings { get; }

    // Pause the whole queue. A running item may become eligible for retry while we pause.
    internal static bool WithQueuePaused(IList<BulkUninstallEntry> queue, Action review)
    {
        var pending = queue.Where(x => x.CurrentStatus == UninstallStatus.Waiting).ToArray();
        try
        {
            foreach (var entry in pending) entry.Pause();
            if (queue.Any(x => x.IsRunning || x.CurrentStatus == UninstallStatus.Waiting)) return false;
            review();
            return true;
        }
        finally
        {
            foreach (var entry in pending) entry.Resume();
        }
    }

    internal bool CanDelete(InventorySnapshot current) =>
        !_consumed && Warnings.Count == 0 && ReferenceEquals(_source, current);

    // Called on the UI thread after confirmation and before starting the deletion worker.
    internal bool TryBeginRemoval(InventorySnapshot current, IReadOnlyList<IJunkResult> selected, Action invalidate)
    {
        if (!CanDelete(current) || selected.Count == 0) return false;
        var available = new HashSet<IJunkResult>(Candidates, ReferenceEqualityComparer.Instance);
        if (!selected.All(available.Remove)) return false;
        _consumed = true;
        _attempted?.Record(selected);
        invalidate();
        return true;
    }
}

// A refreshed app can carry a new instance of the same built-in command or Scoop folder.
// Other results are freshly discovered and may legitimately be offered on a later pass.
internal sealed class BatchCleanupHistory
{
    private readonly HashSet<IJunkResult> _items = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<(Type, string)> _builtIn = new();

    private static bool IsBuiltIn(IJunkResult item) =>
        item.Source == null && item is RunProcessJunk or FileSystemJunk;

    internal bool Contains(IJunkResult item) => _items.Contains(item) ||
        IsBuiltIn(item) && _builtIn.Contains((item.GetType(), item.GetDisplayName()));

    internal void Record(IEnumerable<IJunkResult> items)
    {
        foreach (var item in items)
        {
            _items.Add(item);
            if (IsBuiltIn(item)) _builtIn.Add((item.GetType(), item.GetDisplayName()));
        }
    }
}

// Keep successes per target, even when a later item fails or the user cancels.
internal sealed class CleanupOutcome
{
    private readonly HashSet<ApplicationUninstallerEntry> _targets;
    private readonly HashSet<ApplicationUninstallerEntry> _processed = new();

    internal CleanupOutcome(IEnumerable<ApplicationUninstallerEntry> targets) => _targets = new(targets);

    internal IReadOnlyCollection<ApplicationUninstallerEntry> ProcessedApplications => _processed;

    internal void Process(IJunkResult item)
    {
        item.Delete();
        // A command launch alone doesn't verify removal.
        if (item is not RunProcessJunk && item.Application != null && _targets.Contains(item.Application))
            _processed.Add(item.Application);
    }
}
