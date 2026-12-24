using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Klocman.Tools;
using UninstallTools.Factory;
using UninstallTools.Junk.Containers;

namespace UninstallTools.Junk;

// A review belongs to a particular discovery pass. Never reuse it after a change,
// including a failed or cancelled attempt that may have changed only some items.
public sealed class CleanupReview
{
    private readonly InventorySnapshot _source;
#nullable enable annotations
    private readonly Dictionary<RegistryKeyJunk, RegistryReview?> _registry = new(ReferenceEqualityComparer.Instance);
#nullable restore annotations
    private readonly BatchCleanupHistory _attempted;
    private IJunkResult[] _selection;
    private Dictionary<IJunkResult, List<IJunkResult>> _pending;
    public IReadOnlyList<IJunkResult> Actions { get; private set; } = [];
    private readonly HashSet<IJunkResult> _removed = new(ReferenceEqualityComparer.Instance);

    public CleanupReview(InventorySnapshot source, Func<Action<Exception>, IEnumerable<IJunkResult>> scan,
        BatchCleanupHistory attempted = null)
    {
        if (!source.CanClean) throw new InvalidOperationException("Cleanup requires a complete, nonempty inventory.");
        _source = source;
        _attempted = attempted;
        var warnings = new List<Exception>();
        Candidates = scan(warnings.Add).Where(x => attempted?.Contains(x) != true).ToList();
        foreach (var item in Candidates.OfType<RegistryKeyJunk>())
        {
            try { _registry[item] = RegistryReview.Capture(item); }
            catch (SystemException ex) when (ex is not OperationCanceledException) { warnings.Add(ex); }
        }
        Warnings = warnings;
    }

    public IReadOnlyList<IJunkResult> Candidates { get; }
    public IReadOnlyList<Exception> Warnings { get; }

    public bool ShouldPreview(bool showLowConfidence) =>
        Candidates.Any(x => Warnings.Count > 0 || showLowConfidence || x.Confidence.GetRawConfidence() >= 0);

    public bool CanDelete(InventorySnapshot current) =>
        _selection == null && Warnings.Count == 0 && ReferenceEquals(_source, current);

    // Called on the UI thread after confirmation and before starting the deletion worker.
    public bool TryBeginRemoval(InventorySnapshot current, IReadOnlyList<IJunkResult> selected, Action invalidate)
    {
        if (!CanDelete(current) || selected.Count == 0) return false;
        var available = new HashSet<IJunkResult>(Candidates, ReferenceEqualityComparer.Instance);
        if (!selected.All(available.Remove)) return false;
        var selection = CleanupSelection.Group(Candidates, selected);
        if (selection == null) return false;
        _selection = selected.ToArray();
        _pending = selection;
        Actions = selection.Keys.OrderByDescending(x => x is RunProcessJunk)
            .ThenByDescending(x => x is StartupJunkNode).ToArray();
        invalidate();
        return true;
    }

    public void Process(IJunkResult item)
    {
        if (_pending == null || !_pending.Remove(item, out var group))
            throw new InvalidOperationException("This item was not selected or was already attempted.");

        // An attempted action can have side effects even when it throws. Unstarted items
        // remain eligible for a fresh review if the user cancels the batch.
        // The action validates its own path immediately before recycling it. Covered rows
        // also need revalidation even though their Delete methods will not be called.
        foreach (var path in group.OfType<FileSystemJunk>())
            if (!ReferenceEquals(path, item)) path.ValidateForRemoval();
        foreach (var registryItem in group.OfType<RegistryKeyJunk>())
            RegistryReview.Validate(registryItem, _registry[registryItem]);
        if (_attempted != null)
            foreach (var member in group) _attempted.Record(member);
        item.Delete();
        _removed.UnionWith(group);
    }

    // Each application needs a successful removal for every item selected for it.
    // A command alone does not establish that the application was removed.
    public IReadOnlyCollection<ApplicationUninstallerEntry> CompletedApplications(
        IReadOnlyCollection<ApplicationUninstallerEntry> targets) =>
        (_selection ?? []).GroupBy(x => x.Application)
            .Where(group => group.Any(x => x is not RunProcessJunk) && group.All(_removed.Contains))
            .Select(group => group.Key).OfType<ApplicationUninstallerEntry>().Where(targets.Contains).ToArray();

    // A removed shortcut, cache or startup entry is not evidence that the product is gone.
    // The operator must have removed an installation marker and no known marker may remain.
    public IReadOnlyCollection<ApplicationUninstallerEntry> VerifiedManualRemovals(
        IReadOnlyCollection<ApplicationUninstallerEntry> targets) =>
        CompletedApplications(targets).Where(HasRemovalEvidence).ToArray();

    private bool HasRemovalEvidence(ApplicationUninstallerEntry app)
    {
        if (app.UninstallerKind is UninstallerType.Steam or UninstallerType.Oculus) return false;
        if (app.IsRegistered && !app.IsRegistryKeyDefinitelyMissing()) return false;
        var deletedKey = app.IsRegistered && _removed.Any(item => item.Application == app &&
            item is RegistryKeyJunk key and not RegistryValueJunk &&
            string.Equals(key.FullRegKeyPath, RegistryKeyJunk.CanonicalPath(app.RegistryPath), StringComparison.OrdinalIgnoreCase));
        if (string.IsNullOrWhiteSpace(app.InstallLocation)) return deletedKey;
        var location = PathTools.NormalizeFilesystemPathForComparison(app.InstallLocation);
        if (location == null) return false;
        try
        {
            File.GetAttributes(app.InstallLocation);
            return false;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return deletedKey || _removed.Any(item => item.Application == app &&
                item is FileSystemJunk { Path: DirectoryInfo } folder &&
                string.Equals(location, PathTools.NormalizeFilesystemPathForComparison(folder.ReviewedPath),
                    StringComparison.OrdinalIgnoreCase));
        }
        catch (SystemException) { return false; }
    }
}

// A refreshed app can carry a new instance of the same built-in command or Scoop folder.
// Other results are freshly discovered and may legitimately be offered on a later pass.
public sealed class BatchCleanupHistory
{
    private readonly HashSet<IJunkResult> _items = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<(Type, string)> _builtIn = new();

    private static bool IsBuiltIn(IJunkResult item) =>
        item.Source == null && item is RunProcessJunk or FileSystemJunk;

    public bool Contains(IJunkResult item) => _items.Contains(item) ||
        IsBuiltIn(item) && _builtIn.Contains((item.GetType(), item.GetDisplayName()));

    internal void Record(IJunkResult item)
    {
        _items.Add(item);
        if (IsBuiltIn(item)) _builtIn.Add((item.GetType(), item.GetDisplayName()));
    }
}
