#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Klocman;
using Klocman.Tools;
using UninstallTools.Factory;
using UninstallTools.Junk.Containers;
using UninstallTools.Junk.Finders.Drive;
using UninstallTools.Junk.Finders.Misc;

namespace UninstallTools.Junk;

// A review belongs to a particular discovery pass. Never reuse it after a change,
// including a failed or cancelled attempt that may have changed only some items.
public sealed class CleanupReview
{
    private readonly InventorySnapshot _source;
    private RemovalPolicy? _execution;
    private readonly Dictionary<FileSystemJunk, RemovalPlan?> _directories = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<RegistryKeyJunk, RegistryReview?> _registry = new(ReferenceEqualityComparer.Instance);
    private readonly BatchCleanupHistory? _attempted;
    private IJunkResult[]? _selection;
    private Dictionary<IJunkResult, List<IJunkResult>>? _pending;
    public IReadOnlyList<IJunkResult> Actions { get; private set; } = [];
    private readonly HashSet<IJunkResult> _removed = new(ReferenceEqualityComparer.Instance);

    public CleanupReview(InventorySnapshot source, Func<Action<Exception>, IEnumerable<IJunkResult>> scan,
        BatchCleanupHistory? attempted = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(scan);
        if (!source.CanClean) throw new InvalidOperationException("Cleanup requires a complete, nonempty inventory.");
        _source = source;
        _attempted = attempted;
        var warnings = new List<Exception>();
        Candidates = scan(warnings.Add).Where(x => attempted?.Contains(x) != true).ToList();
        var policy = new RemovalPolicy(source.Entries, source.CustomProgramFiles);
        var budget = ScanBudget.FileTree();
        foreach (var item in Candidates)
        {
            try
            {
                if (!policy.Allows(item))
                    throw new IOException($"This item is shared or protected: {item.GetDisplayName()}");
                if (item is RegistryKeyJunk registry)
                {
                    RegistryRemoval.VerifyRegistration(registry);
                    _registry[registry] = RegistryReview.Capture(registry);
                }
                else if (item is FileSystemJunk { Path: DirectoryInfo } folder)
                {
                    // A null plan means one root will be recycled by Windows. Weak or
                    // manually located candidates still need individual verification.
                    if (policy.IsWholeInstallation(folder))
                    {
                        folder.ValidateForRemoval();
                        _directories.Add(folder, null);
                    }
                    else
                    {
                        // A manual review may target an entry in this inventory. A previously
                        // removed registration must never fall back to recursive removal.
                        if (folder.Source is InstallLocationScanner && folder.Application is { IsRegistered: true } app &&
                            !source.Entries.Contains(app))
                            throw new IOException($"Cannot confirm removal of the registered installation: {folder.ReviewedPath}");
                        _directories.Add(folder, FolderRemoval.Review(folder.ReviewedPath, budget: budget));
                    }
                }
            }
            catch (SystemException ex) when (ex is not OperationCanceledException) { warnings.Add(ex); }
        }
        Warnings = warnings;
    }

    public static CleanupReview ForRegistrations(InventorySnapshot source, IReadOnlyList<ApplicationUninstallerEntry> targets)
    {
        ArgumentNullException.ThrowIfNull(targets);
        return new CleanupReview(source, _ => RegistryRemoval.Registrations(source, targets));
    }

    public IReadOnlyList<IJunkResult> Candidates { get; }
    public IReadOnlyList<Exception> Warnings { get; }

    public bool ShouldPreview(bool showLowConfidence) =>
        Candidates.Any(x => Warnings.Count > 0 || showLowConfidence || x.Confidence.RawConfidence >= 0);

    public bool CanDelete(InventorySnapshot current) =>
        _selection == null && Warnings.Count == 0 && ReferenceEquals(_source, current);

    // Called on the UI thread after confirmation and before starting the deletion worker.
    public bool TryBeginRemoval(InventorySnapshot current, IReadOnlyList<IJunkResult> selected, Action invalidate)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(selected);
        ArgumentNullException.ThrowIfNull(invalidate);
        if (!CanDelete(current) || selected.Count == 0) return false;
        var available = new HashSet<IJunkResult>(Candidates, ReferenceEqualityComparer.Instance);
        if (!selected.All(available.Remove)) return false;
        var selection = CleanupSelection.Group(Candidates, selected);
        if (selection == null) return false;
        var execution = new RemovalPolicy(current.Entries, current.CustomProgramFiles);
        if (!selected.All(execution.Allows)) return false;
        _execution = execution;
        _selection = selected.ToArray();
        _pending = selection;
        Actions = selection.Keys.OrderByDescending(x => x is StartupJunkNode).ToArray();
        invalidate();
        return true;
    }

    public void Process(IJunkResult item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (_execution == null || _pending == null || !_pending.Remove(item, out var group))
            throw new InvalidOperationException("This item was not selected or was already attempted.");

        // An attempted action can have side effects even when it throws. Unstarted items
        // remain eligible for a fresh review if the user cancels the batch.
        foreach (var member in group)
        {
            if (!_execution.Allows(member)) throw new IOException($"This item is shared or protected: {member.GetDisplayName()}");
            if (member is FileSystemJunk path)
            {
                path.ValidateForRemoval();
                if (member.Source is ShortcutTarget shortcut) shortcut.Verify(path);
                if (_directories.TryGetValue(path, out var plan))
                {
                    if (plan != null) plan.ValidateContents();
                    else if (!_execution.IsWholeInstallation(path))
                        throw new IOException($"The installation was registered again: {path.ReviewedPath}");
                }
            }
            else if (member is RegistryKeyJunk registry)
            {
                RegistryRemoval.VerifyRegistration(registry);
                RegistryReview.Validate(registry, _registry[registry]);
            }
        }
        if (_attempted != null)
            foreach (var member in group) _attempted.Record(member);
        ((JunkResultBase)item).Delete();
        _removed.UnionWith(group);
    }

    // Each application needs a successful removal for every item selected for it.
    public IReadOnlyCollection<ApplicationUninstallerEntry> CompletedApplications(
        IReadOnlyCollection<ApplicationUninstallerEntry> targets) =>
        (_selection ?? []).GroupBy(x => x.Application)
            .Where(group => group.All(_removed.Contains))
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
        var deletedKey = app.IsRegistered && app.RegistryPath is { } registryPath && _removed.Any(item => item.Application == app &&
            item is RegistryKeyJunk key and not RegistryValueJunk &&
            string.Equals(key.FullRegKeyPath, RegistryKeyJunk.CanonicalPath(registryPath), StringComparison.OrdinalIgnoreCase));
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
        catch (Exception ex) when (ExternalFailure.Path(ex)) { return false; }
    }
}

// A cancelled batch must not repeat an attempted removal. Scanners can return
// new candidates, but a manually supplied path remains the same across reviews.
public sealed class BatchCleanupHistory
{
    private readonly HashSet<IJunkResult> _items = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<(Type, string)> _manualFiles = new();

    private static bool IsManualFile(IJunkResult item) =>
        item.Source == null && item is FileSystemJunk;

    public bool Contains(IJunkResult item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return _items.Contains(item) || IsManualFile(item) && _manualFiles.Contains((item.GetType(), item.GetDisplayName()));
    }

    internal void Record(IJunkResult item)
    {
        _items.Add(item);
        if (IsManualFile(item)) _manualFiles.Add((item.GetType(), item.GetDisplayName()));
    }
}
