#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Klocman;
using Klocman.Tools;
using UninstallTools.Factory;
using UninstallTools.Junk.Confidence;
using UninstallTools.Junk.Containers;
using UninstallTools.Junk.Finders.Drive;
using UninstallTools.Junk.Finders.Misc;
using UninstallTools.Junk.Finders.Registry;

namespace UninstallTools.Junk;

public sealed class CleanupReview
{
    private readonly InventorySnapshot _source;
    private readonly bool _afterUninstall;
    private RemovalPolicy? _execution;
    private readonly Dictionary<FileSystemJunk, (RemovalPlan Plan, bool WholeInstallation)> _directories =
        new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, Func<bool>> _cacheFiles = new(StringComparer.Ordinal);
    private readonly Dictionary<RegistryKeyJunk, RegistryReview?> _registry = new(ReferenceEqualityComparer.Instance);
    private readonly BatchCleanupHistory? _attempted;
    private IJunkResult[]? _selection;
    private Dictionary<IJunkResult, List<IJunkResult>>? _pending;
    public IReadOnlyList<IJunkResult> Actions { get; private set; } = [];
    internal int RemovedCount => _removed.Count;
    private readonly HashSet<IJunkResult> _removed = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, FileSystemGuard.Identity> _removedFiles = new(StringComparer.OrdinalIgnoreCase);

    public CleanupReview(InventorySnapshot source, Func<Action<Exception>, IEnumerable<IJunkResult>> scan,
        BatchCleanupHistory? attempted = null, bool afterUninstall = false)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(scan);
        if (!source.CanClean) throw new InvalidOperationException("Cleanup requires a complete, nonempty inventory.");
        _source = source;
        _attempted = attempted;
        _afterUninstall = afterUninstall;
        var warnings = new List<Exception>();
        var candidates = scan(warnings.Add).Where(x => attempted?.Contains(x) != true).ToList();
        candidates.RemoveAll(item => item is FileSystemJunk file &&
            (!file.CanReview || ProtectedPath(file)));
        var policy = new RemovalPolicy(source.Entries, source.CustomProgramFiles, afterUninstall);
        var budget = ScanBudget.FileTree();
        // Whole profiles can exhaust the traversal allowance on their own.
        // Keep independent choices for caches available in the same review.
        var dataBudget = ScanBudget.FileTree();
        var cacheBudget = ScanBudget.FileTree();
        foreach (var item in candidates)
        {
            try
            {
                if (!policy.Allows(item))
                    throw new IOException($"This item is shared or protected: {item.GetDisplayName()}");
                if (item is RegistryKeyJunk registry)
                {
                    RegistryRemoval.VerifyRegistration(registry);
                    _registry[registry] = RegistryReview.Capture(registry);
                    if (afterUninstall && registry.Source is FileRegistration server && server.OrphanedServer(registry))
                        _automaticServers.Add(registry);
                }
                else if (item is FileSystemJunk { Path: DirectoryInfo } folder)
                {
                    var whole = policy.IsWholeInstallation(folder);
                    if (!whole && folder.Source is InstallLocationScanner &&
                        folder.Application is { IsRegistered: true } app && !source.Entries.Contains(app))
                        throw new IOException($"Cannot confirm removal of the registered installation: {folder.ReviewedPath}");
                    try
                    {
                        folder.ValidateForRemoval();
                        var limit = folder.Source is not ApplicationDataHints ? budget :
                            ApplicationDataHints.IsCacheDirectory(folder.Path.Name) ? cacheBudget : dataBudget;
                        var plan = FolderRemoval.Review(folder.ReviewedPath, limit, forCleanup: true);
                        if (folder.Source is ApplicationDataHints or CommonDriveJunkScanner)
                        {
                            foreach (var entry in plan.Entries)
                                if (entry.Info is FileInfo file) ReviewFile(folder, file);
                        }
                        _directories.Add(folder, (plan, whole));
                    }
                    catch (Exception ex) when (ExternalFailure.Path(ex))
                    {
                        System.Diagnostics.Trace.WriteLine(ex);
                    }
                }
                else if (item is FileSystemJunk { Path: FileInfo file, Source: ApplicationDataHints } hint)
                    ReviewFile(hint, file);
            }
            catch (SystemException ex) when (ex is not OperationCanceledException)
            {
                if (item is SoftwareRegKeyScanner.ScoredKey) item.Confidence.Add(ConfidenceRecords.DirectoryStillUsed);
                warnings.Add(ex);
            }
        }
        candidates.RemoveAll(item => item is FileSystemJunk { Path: DirectoryInfo } folder &&
            !_directories.ContainsKey(folder));
        Candidates = candidates;
        Warnings = warnings;
    }

    // A cache name is a hint, not evidence of ownership. Remember the reviewed
    // bytes once even if a file also appears under several candidate directories.
    private void ReviewFile(FileSystemJunk item, FileInfo file)
    {
        if (!ApplicationDataHints.IsCacheData(file)) return;
        if (!_cacheFiles.ContainsKey(file.FullName))
            _cacheFiles.Add(file.FullName, VerifiedCache.Unchanged(file.FullName));
        if (item.Confidence.Recommended)
            item.Confidence.Add(ConfidenceRecords.FilesArePresent with { Ambiguous = true });
    }

    private void CheckCacheFile(string path)
    {
        if (_cacheFiles.TryGetValue(path, out var unchanged) && !unchanged())
            throw new IOException($"The cache file changed. Scan again: {path}");
    }

    public static CleanupReview ForRegistrations(InventorySnapshot source, IReadOnlyList<ApplicationUninstallerEntry> targets)
    {
        ArgumentNullException.ThrowIfNull(targets);
        return new CleanupReview(source, _ => RegistryRemoval.Registrations(source, targets));
    }

    private static bool ProtectedPath(FileSystemJunk file) => RecoveryData.IsProtectedPath(file.ReviewedPath,
        file is { Path: FileInfo, Source: FactoryFile original } ? original.DocumentsRoot : null);

    public IReadOnlyList<IJunkResult> Candidates { get; }
    public IReadOnlyList<Exception> Warnings { get; }

    // Whole folders, uninstall registrations, startup entries and name-only hints stay manual.
    public IReadOnlyList<IJunkResult> AutomaticItems => !_afterUninstall || Warnings.Count != 0 ? [] :
        Candidates.Where(item => item.Confidence.HasDirectEvidence && item.Application is { } app &&
            RemovalPolicy.CanSuggestByName(app) &&
            (item is FileSystemJunk { Path: FileInfo, Source: VerifiedCache or ProfileFile or FactoryFile or ShortcutTarget } ||
             item is RegistryKeyJunk key && _registry[key] != null && VerifiedKey(key))).ToArray();

    private bool VerifiedKey(RegistryKeyJunk key) =>
        key is not RegistryValueJunk && (key.Source is OwnedRegistry ||
            _automaticServers.Contains(key));

    private readonly HashSet<RegistryKeyJunk> _automaticServers = new(ReferenceEqualityComparer.Instance);
    private readonly List<string> _backups = [];
    internal IReadOnlyList<string> RegistryBackups => _backups;
    internal Func<RegistryKeyJunk, string> SaveRegistry { private get; init; } = AutomaticRegistryBackup.Save;

    public bool ShouldPreview(bool showLowConfidence) =>
        Candidates.Count != 0 && (_afterUninstall || Warnings.Count != 0 || showLowConfidence ||
                Candidates.Any(x => x.Confidence.RawConfidence >= 0));

    public bool CanDelete(InventorySnapshot current) =>
        _selection == null && Warnings.Count == 0 && ReferenceEquals(_source, current);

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
        var execution = new RemovalPolicy(current.Entries, current.CustomProgramFiles, _afterUninstall, _removedFiles);
        if (!selected.All(execution.Allows)) return false;
        try
        {
            foreach (var item in selected)
            {
                if (item is SoftwareRegKeyScanner.ScoredKey key)
                    RegistryReview.Validate(key, _registry[key]);
                else if (item is FileSystemJunk { Source: ApplicationDataHints or CommonDriveJunkScanner } hint)
                    ValidatePath(hint, execution);
            }
        }
        catch (Exception error) when (ExternalFailure.Path(error) || error is InvalidDataException) { return false; }
        _execution = execution;
        _selection = selected.ToArray();
        _pending = selection;
        Actions = selection.Keys.OrderByDescending(x => x is StartupJunkNode).ToArray();
        invalidate();
        return true;
    }

    private void ValidatePath(FileSystemJunk path, RemovalPolicy policy)
    {
        path.ValidateForRemoval();
        if (ProtectedPath(path))
            throw new IOException($"This item may contain personal data: {path.ReviewedPath}");
        if (path.Source is ShortcutTarget shortcut) shortcut.Verify(path);
        if (path.Path is not DirectoryInfo)
        {
            CheckCacheFile(path.ReviewedPath);
            return;
        }

        var (plan, whole) = _directories[path];
        if (whole && !policy.IsWholeInstallation(path))
            throw new IOException($"The installation was registered again: {path.ReviewedPath}");
        plan.ValidateContents();
        if (_cacheFiles.Count != 0)
            foreach (var entry in plan.Entries)
                if (entry.Info is FileInfo file) CheckCacheFile(file.FullName);
    }

    public void Process(IJunkResult item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (_execution == null || _pending == null || !_pending.Remove(item, out var group))
            throw new InvalidOperationException("This item was not selected or was already attempted.");

        foreach (var member in group)
        {
            if (!_execution.Allows(member))
            {
                if (member.Source is ProfileFile)
                    throw new IOException($"Cannot verify this profile file. Scan again: {member.GetDisplayName()}");
                throw new IOException($"This item is shared or protected: {member.GetDisplayName()}");
            }
            if (member is FileSystemJunk path)
                ValidatePath(path, _execution);
            else if (member is RegistryKeyJunk registry)
            {
                RegistryRemoval.VerifyRegistration(registry);
                RegistryReview.Validate(registry, _registry[registry]);
                VerifyServer(registry);
            }
        }
        if (_afterUninstall && item is RegistryKeyJunk key)
        {
            // Export the actual deletion root. Check the reviewed snapshot and ownership
            // on both sides of the write, even if a manual backup setting is disabled.
            _backups.Add(SaveRegistry(key));
            if (!_execution.Allows(key)) throw new IOException($"Registry ownership changed: {key.FullRegKeyPath}");
            RegistryRemoval.VerifyRegistration(key);
            RegistryReview.Validate(key, _registry[key]);
            VerifyServer(key);
        }
        if (_attempted != null)
            foreach (var member in group)
                _attempted.Record(member, member is RegistryKeyJunk registry ? _registry[registry] : null);
        ((JunkResultBase)item).Delete();
        _removed.UnionWith(group);
        // Only a completed action can account for evidence missing from a later action.
        foreach (var member in group)
            if (member is FileSystemJunk { Path: FileInfo, ReviewedIdentity: { } identity } file)
                _removedFiles[file.ReviewedPath] = identity;
    }

    private void VerifyServer(RegistryKeyJunk key)
    {
        if (_automaticServers.Contains(key) && key.Source is FileRegistration server && !server.OrphanedServer(key))
            throw new IOException($"File registration is no longer orphaned: {key.FullRegKeyPath}");
    }

    public IReadOnlyCollection<ApplicationUninstallerEntry> CompletedApplications(
        IReadOnlyCollection<ApplicationUninstallerEntry> targets) =>
        (_selection ?? []).GroupBy(x => x.Application)
            .Where(group => group.All(_removed.Contains))
            .Select(group => group.Key).OfType<ApplicationUninstallerEntry>().Where(targets.Contains).ToArray();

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

public sealed class BatchCleanupHistory
{
    private readonly HashSet<IJunkResult> _items = new(ReferenceEqualityComparer.Instance);
    private readonly record struct Target(Type Kind, Type? Source, string Path, string? Value = null);

    private readonly HashSet<(Target, FileSystemGuard.Identity)> _files = [];
    private readonly Dictionary<Target, List<RegistryReview>> _registry = [];
    private readonly HashSet<(Target, Type, string, object?)> _startup = [];

    private static (Target, Type, string, object?) StartupKey(StartupJunkNode item, string name) =>
        (Key(item, name), item.Entry.GetType(), item.Entry.Command, item.Entry.ReviewVersion);

    private static Target Key(IJunkResult item, string path, string? value = null) =>
        new(item.GetType(), item.Source?.GetType(), path.ToUpperInvariant(), value?.ToUpperInvariant());

    private static Target Key(RegistryKeyJunk registry) =>
        Key(registry, registry.FullRegKeyPath, (registry as RegistryValueJunk)?.ValueName);

    public bool Contains(IJunkResult item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (_items.Contains(item)) return true;
        switch (item)
        {
            case FileSystemJunk { ReviewedIdentity: { } identity } file:
                return _files.Contains((Key(file, file.ReviewedPath), identity));
            case RegistryKeyJunk registry when _registry.TryGetValue(Key(registry), out var versions):
                // If the version cannot be read, leave it to normal review validation.
                try
                {
                    var current = RegistryReview.Capture(registry);
                    return versions.Exists(x => x.Matches(current));
                }
                catch (Exception error) when (ExternalFailure.Path(error)) { return false; }
            case StartupJunkNode startup when startup.Entry.FullLongName is { Length: > 0 } name:
                return _startup.Contains(StartupKey(startup, name));
            default:
                return false;
        }
    }

    internal void Record(IJunkResult item, RegistryReview? snapshot = null)
    {
        // The same startup model can be moved or edited between scans.
        if (item is StartupJunkNode startup && startup.Entry.FullLongName is { Length: > 0 } name)
        {
            _startup.Add(StartupKey(startup, name));
            return;
        }
        _items.Add(item);
        switch (item)
        {
            case FileSystemJunk { ReviewedIdentity: { } identity } file:
                _files.Add((Key(file, file.ReviewedPath), identity));
                break;
            case RegistryKeyJunk registry when snapshot != null:
                var key = Key(registry);
                if (!_registry.TryGetValue(key, out var versions)) _registry.Add(key, versions = []);
                versions.Add(snapshot);
                break;
        }
    }
}
