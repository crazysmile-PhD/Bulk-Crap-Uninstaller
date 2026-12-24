using System;
using System.Collections.Generic;
using System.Linq;
using BulkCrapUninstaller.Functions.ApplicationList;
using UninstallTools;
using UninstallTools.Junk.Containers;

namespace BulkCrapUninstaller.Functions;

// A review belongs to a particular discovery pass. Never reuse it after a change,
// including a failed or cancelled attempt that may have changed only some items.
internal sealed class CleanupReview
{
    private readonly InventorySnapshot _source;
    private readonly BatchCleanupHistory _attempted;
    private IJunkResult[] _selection;
    private HashSet<IJunkResult> _pending;
    private readonly HashSet<IJunkResult> _removed = new(ReferenceEqualityComparer.Instance);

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

    internal bool ShouldPreview(bool showLowConfidence) =>
        Candidates.Any(x => Warnings.Count > 0 || showLowConfidence || x.Confidence.GetRawConfidence() >= 0);

    internal bool CanDelete(InventorySnapshot current) =>
        _selection == null && Warnings.Count == 0 && ReferenceEquals(_source, current);

    // Called on the UI thread after confirmation and before starting the deletion worker.
    internal bool TryBeginRemoval(InventorySnapshot current, IReadOnlyList<IJunkResult> selected, Action invalidate)
    {
        if (!CanDelete(current) || selected.Count == 0) return false;
        var available = new HashSet<IJunkResult>(Candidates, ReferenceEqualityComparer.Instance);
        if (!selected.All(available.Remove)) return false;
        _selection = selected.ToArray();
        _pending = new HashSet<IJunkResult>(_selection, ReferenceEqualityComparer.Instance);
        invalidate();
        return true;
    }

    internal void Process(IJunkResult item)
    {
        if (_pending == null || !_pending.Remove(item))
            throw new InvalidOperationException("This item was not selected or was already attempted.");

        // An attempted action can have side effects even when it throws. Unstarted items
        // remain eligible for a fresh review if the user cancels the batch.
        _attempted?.Record(item);
        item.Delete();
        _removed.Add(item);
    }

    // Each application needs a successful removal for every item selected for it.
    // A command alone does not establish that the application was removed.
    internal IReadOnlyCollection<ApplicationUninstallerEntry> CompletedApplications(
        IReadOnlyCollection<ApplicationUninstallerEntry> targets) =>
        (_selection ?? []).Where(x => x.Application != null && targets.Contains(x.Application))
            .GroupBy(x => x.Application)
            .Where(group => group.Any(x => x is not RunProcessJunk) && group.All(_removed.Contains))
            .Select(group => group.Key).ToArray();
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

    internal void Record(IJunkResult item)
    {
        _items.Add(item);
        if (IsBuiltIn(item)) _builtIn.Add((item.GetType(), item.GetDisplayName()));
    }
}
