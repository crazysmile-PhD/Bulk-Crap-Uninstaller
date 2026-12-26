#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using BulkCrapUninstaller.Forms;
using BulkCrapUninstaller.Functions.ApplicationList;
using BulkCrapUninstaller.Functions.Tools;
using BulkCrapUninstaller.Properties;
using Klocman;
using Klocman.Extensions;
using Klocman.Forms;
using Klocman.Forms.Tools;
using Klocman.Tools;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Junk;
using UninstallTools.Junk.Containers;
using UninstallTools.Uninstaller;

namespace BulkCrapUninstaller.Functions
{
    internal class AppUninstaller
    {
        private readonly UninstallerListViewUpdater _listView;
        private readonly Action<bool> _lockApplication;
        private readonly Action<bool> _visibleCallback;
        private readonly Settings _settings = Settings.Default;
        private readonly UninstallGate _operations = new();
        internal string? LastDeepCleanup { get; private set; }
        internal object FileAccess => _operations.FileAccess;

        internal AppUninstaller(UninstallerListViewUpdater listView, Action<bool> applicationLockCallback, Action<bool> visibleCallback)
        {
            _listView = listView ?? throw new ArgumentNullException(nameof(listView));
            _lockApplication = applicationLockCallback ?? throw new ArgumentNullException(nameof(applicationLockCallback));
            _visibleCallback = visibleCallback;
        }

        public static bool ExportUninstallers(IEnumerable<ApplicationUninstallerEntry> itemsToExport, string filename)
        {
            var applicationUninstallerEntries = itemsToExport as List<ApplicationUninstallerEntry> ??
                                                itemsToExport.ToList();
            if (applicationUninstallerEntries.Count <= 0)
                return false;

            try
            {
                ApplicationEntrySerializer.SerializeApplicationEntries(filename, applicationUninstallerEntries);
            }
            catch (Exception ex) when (ExternalFailure.Deployment(ex) || ex is System.Xml.XmlException)
            {
                MessageBoxes.ExportFailed(ex.Message, MessageBoxes.DefaultOwner);
                return false;
            }
            return true;
        }

        public void RunUninstall(IEnumerable<ApplicationUninstallerEntry> selectedUninstallers, bool quiet) =>
            RunUninstall(selectedUninstallers, quiet, null);

        private void RunUninstall(IEnumerable<ApplicationUninstallerEntry> selectedUninstallers, bool quiet,
            InventorySnapshot? pickedFrom)
        {
            ActivityHistory.Current.Record(quiet ? ReportActivity.QuietUninstall : ReportActivity.Uninstall);
            using var operation = TryBeginOperation();
            if (operation == null) return;

            try
            {
                var targetList = new List<ApplicationUninstallerEntry>(selectedUninstallers);

                if (!_settings.AdvancedDisableProtection)
                {
                    var protectedTargets = targetList.Where(x => x.IsProtected).ToList();
                    if (
                        MessageBoxes.ProtectedItemsWarningQuestion(protectedTargets.Select(x => x.DisplayName).ToArray()) ==
                        MessageBoxes.PressedButton.Cancel)
                        return;

                    targetList.RemoveAll(protectedTargets);
                }

                if (targetList.Count > 0)
                {
                    _lockApplication(true);

                    IReadOnlyList<BulkUninstallEntry> taskEntries;
                    UninstallOptions options;

                    using (var wizard = new BeginUninstallTaskWizard())
                    {
                        wizard.Initialize(targetList, _listView.AllUninstallers.ToList(), quiet);

                        wizard.StartPosition = FormStartPosition.CenterParent;
                        if (wizard.ShowDialog(MessageBoxes.DefaultOwner) != DialogResult.OK || wizard.Results.Count == 0)
                            return;

                        taskEntries = wizard.Results;
                        options = wizard.Options;
                    }

                    var folders = taskEntries.Select(item => item.UninstallerEntry)
                        .Where(app => app.UninstallerKind == UninstallerType.SimpleDelete).ToList();
                    if (folders.Count > 0 && !CanScan(false)) return;
                    if (pickedFrom != null && (!ReferenceEquals(_listView.Snapshot, pickedFrom) || !_listView.HasCurrentSources))
                    {
                        MessageBoxes.IncompleteScan(true, _listView.Snapshot.Warnings);
                        return;
                    }
                    var inventory = pickedFrom?.IncludingPickedApplications(targetList) ?? _listView.Snapshot;
                    if (!inventory.CanRemoveFolders(folders))
                    {
                        MessageBoxes.ProtectedItemError(string.Join(Environment.NewLine, folders.Select(app => app.InstallLocation)));
                        return;
                    }

                    using var restore = new SystemRestore();
                    if (!options.CanBegin(() => restore.Begin(taskEntries.Count))) return;

                    _visibleCallback(false);
                    if (!options.Simulate)
                    {
                        LastDeepCleanup = null;
                        _listView.InvalidateInventory();
                    }

                    if (options.RunCommands && _settings.ExternalPreCommands.IsNotEmpty())
                    {
                        var error = LoadingDialog.ShowDialog(
                            MessageBoxes.DefaultOwner, Localisable.LoadingDialogTitlePreUninstallCommands,
                            controller => RunExternalCommands(_settings.ExternalPreCommands, controller));
                        if (error != null)
                        {
                            if (error is not null and not OperationCanceledException) PremadeDialogs.GenericError(error);
                            return;
                        }
                    }

                    using var status = UninstallManager.CreateBulkUninstallTask(taskEntries, GetConfiguration(taskEntries.Any(entry => entry.IsSilentPossible), options.Simulate));
                    status.OneLoudLimit = _settings.UninstallConcurrentOneLoud;
                    status.ConcurrentUninstallerCount = _settings.UninstallConcurrency
                        ? _settings.UninstallConcurrentMaxCount
                        : 1;
                    status.Start();

                    var attempted = new BatchCleanupHistory();
                    UninstallProgressWindow.ShowUninstallDialog(status, entries =>
                    {
                        if (!options.Simulate) ReviewDuringUninstall(status, entries, attempted);
                    }, apps => CheckRunningApps(token => RunningApplications.Find(apps, inventory.Entries, true, token)));

                    if (!status.Finished || options.Simulate) return;
                    if (!status.Aborted && !status.AllUninstallersList.Any(x => x.IsRunning))
                        OfferCleanup(status.AllUninstallersList, attempted, options.CleanProfileData);

                    if (options.RunCommands && _settings.ExternalPostCommands.IsNotEmpty())
                    {
                        _listView.InvalidateInventory();
                        var error = LoadingDialog.ShowDialog(
                            MessageBoxes.DefaultOwner, Localisable.LoadingDialogTitlePostUninstallCommands,
                            controller => RunExternalCommands(_settings.ExternalPostCommands, controller));
                        if (error is not null and not OperationCanceledException) PremadeDialogs.GenericError(error);
                    }
                }
                else
                {
                    MessageBoxes.NoUninstallersSelectedInfo();
                }
            }
            catch (ObjectDisposedException ex)
            {

                if (ex.TargetSite?.Name != "CreateHandle") throw;
            }
            finally
            {
                FinishOperation(true);
            }
        }

        private void FinishOperation(bool showMainWindow = false)
        {
            _lockApplication(false);
            if (showMainWindow) _visibleCallback(true);
            if (_listView.RefreshRequired) _listView.InitiateListRefresh();
        }

        private bool CanScan(bool refresh)
        {
            if (refresh) return _listView.RefreshForCleanup();
            if (_listView.Snapshot.CanClean && _listView.HasCurrentSources)
                return true;
            MessageBoxes.IncompleteScan(true, _listView.Snapshot.Warnings);
            return false;
        }

        private void OfferCleanup(IEnumerable<BulkUninstallEntry> task, BatchCleanupHistory attempted,
            bool cleanProfileData)
        {
            var targets = new List<BulkUninstallEntry>();
            var vendorEntries = new List<BulkUninstallEntry>();
            foreach (var entry in task)
            {
                if (JunkManager.CanReviewCompleted(entry)) targets.Add(entry);
                else if (JunkManager.RequiresVendorConfirmation(entry)) vendorEntries.Add(entry);
            }
            if (targets.Count == 0 && vendorEntries.Count == 0) return;
            if (!MessageBoxes.LookForJunkQuestion()) return;
            if (vendorEntries.Count > 0 && MessageBoxes.ConfirmVendorCleanup(vendorEntries))
                targets.AddRange(vendorEntries);
            if (targets.Count > 0 && CanScan(true))
                ReviewJunk(targets.Select(item => item.UninstallerEntry).ToArray(), attempted: attempted,
                    mode: _settings.DeepCleanup ? JunkSearchMode.Deep : JunkSearchMode.Targeted,
                    includeProfileData: cleanProfileData);
        }

        private void ReviewDuringUninstall(BulkUninstallTask task, IReadOnlyCollection<BulkUninstallEntry> selected,
            BatchCleanupHistory attempted)
        {
            try
            {
                if (!task.WithQueuePaused(() =>
                {
                    if (!CanScan(true)) return;
                    var targets = selected.ToDictionary(entry => entry,
                        entry => _listView.Snapshot.ResolveManualTarget(entry.UninstallerEntry));
                    if (!_settings.AdvancedDisableProtection && targets.Values.Any(x => x.IsProtected))
                    {
                        MessageBoxes.ProtectedItemError(targets.Values.First(x => x.IsProtected).DisplayName);
                        return;
                    }
                    var removed = ReviewJunk(targets.Values.Distinct().ToArray(), attempted: attempted);
                    foreach (var (entry, target) in targets)
                        if (removed.Contains(target)) entry.ForceFinished();
                }))
                    MessageBoxes.UninstallAlreadyRunning();
            }
            finally { _listView.InvalidateInventory(); }
        }

        public static IEnumerable<T> SortIntelligently<T>(IEnumerable<T> entries, Func<T, BulkUninstallEntry> entryGetter)
        {
            var query = from x in entries
                        let item = entryGetter(x)
                        orderby

                            item.UninstallerEntry.UninstallerKind == UninstallerType.SimpleDelete ascending,

                            item.IsSilentPossible ascending,

                            item.UninstallerEntry.IsUpdate ascending,

                            item.UninstallerEntry.SystemComponent ascending,
                            item.UninstallerEntry.IsProtected ascending,

                            Math.Round(Math.Floor(Math.Log10(item.UninstallerEntry.EstimatedSize.GetKbSize(true)) + 1) / 4) descending,

                            item.UninstallerEntry.UninstallerKind == UninstallerType.Msiexec descending,

                            item.UninstallerEntry.EstimatedSize.GetKbSize(true) descending
                        select x;
            return query;
        }

        public static IEnumerable<BulkUninstallEntry> SortIntelligently(List<BulkUninstallEntry> taskEntries)
        {
            return SortIntelligently(taskEntries, entry => entry);
        }

        public void AdvancedUninstall(IEnumerable<ApplicationUninstallerEntry> selectedUninstallers, bool excludeSelected = false)
        {
            using var operation = TryBeginOperation();
            if (operation == null) return;
            try
            {
                _lockApplication(true);
                var selected = selectedUninstallers.ToArray();
                if (selected.Length == 0 || !CanScan(false)) return;
                ReviewJunk(selected, excludeSelected ? _listView.AllUninstallers.Except(selected) : null, mode: JunkSearchMode.Extended);
            }
            finally { FinishOperation(); }
        }

        public void SearchForAndRemoveProgramFilesJunk()
        {
            using var operation = TryBeginOperation();
            if (operation == null) return;
            try
            {
                _lockApplication(true);
                if (CanScan(false)) ReviewJunk([], scanOrphans: true);
            }
            catch (ObjectDisposedException) { }
            finally { FinishOperation(); }
        }

        private IReadOnlyCollection<ApplicationUninstallerEntry> ReviewJunk(ApplicationUninstallerEntry[] targets,
            IEnumerable<ApplicationUninstallerEntry>? context = null, bool scanOrphans = false,
            BatchCleanupHistory? attempted = null, JunkSearchMode mode = JunkSearchMode.Targeted,
            bool includeProfileData = false)
        {
            var snapshot = _listView.Snapshot;
            if (!snapshot.CanClean || (!scanOrphans && targets.Length == 0)) return [];
            ActivityHistory.Current.Record(ReportActivity.ReviewLeftovers);
            var inventory = (context ?? snapshot.Entries).ToList();
            var customDirectories = snapshot.CustomProgramFiles;
            CleanupReview? review = null;
            var error = LoadingDialog.ShowDialog(Form.ActiveForm ?? MessageBoxes.DefaultOwner,
                Localisable.LoadingDialogTitleLookingForJunk, controller =>
                {
                    review = new CleanupReview(snapshot, reportError => scanOrphans
                        ? JunkManager.FindProgramFilesJunk(inventory, customDirectories, reportError,
                            _ => controller.CancellationToken.ThrowIfCancellationRequested())
                        : JunkManager.FindJunk(targets, inventory, x => ReportJunkProgress(controller, x),
                            UninstallToolsGlobalConfig.CaptureProgramFileRoots(customDirectories), reportError, mode, includeProfileData), attempted,
                        afterUninstall: mode == JunkSearchMode.Deep);
                    controller.CancellationToken.ThrowIfCancellationRequested();
                });

            if (error != null || review == null)
            {
                if (error is not null and not OperationCanceledException) PremadeDialogs.GenericError(error);
                return [];
            }

            var complete = review.CanDelete(_listView.Snapshot);
            if (!complete) MessageBoxes.IncompleteScan(false, review.Warnings);
            if (complete && mode == JunkSearchMode.Deep)
                LastDeepCleanup = UiText.Format(Localisable.DeepCleanupResult, review.Candidates.Count, 0);
            if (!review.ShouldPreview(_settings.MessagesShowAllBadJunk))
            {
                if (complete && attempted == null) MessageBoxes.NoJunkFoundInfo();
                return [];
            }

            var automatic = mode == JunkSearchMode.Deep && attempted != null && complete && !_settings.AdvancedSimulate;
            IReadOnlyList<IJunkResult>? selectedJunk = automatic
                ? DefaultCleanupSelection(review.AutomaticItems, review.Candidates,
                    _settings.SkipReviewForVerifiedFiles, _settings.SkipReviewForVerifiedRegistry)
                : null;
            if (selectedJunk == null)
            {
                using var junkWindow = new JunkRemoveWindow(review.Candidates, complete && !_settings.AdvancedSimulate,
                    targeted: mode != JunkSearchMode.Extended && !scanOrphans,
                    automaticRegistryBackup: mode == JunkSearchMode.Deep, showLowConfidence: _settings.MessagesShowAllBadJunk);
                if (junkWindow.ShowDialog() != DialogResult.OK) return [];
                selectedJunk = junkWindow.SelectedJunk.ToList();
            }
            if (_settings.AdvancedSimulate || !_listView.HasCurrentSources || !review.CanDelete(_listView.Snapshot))
                return [];
            if (selectedJunk.Count == 0) return [];
            var paths = selectedJunk.OfType<FileSystemJunk>().Select(item => item.Path.FullName).ToArray();
            if (paths.Length != 0 && !CheckRunningApps(token => RunningApplications.Find(paths, false, token))) return [];
            if (!review.TryBeginRemoval(_listView.Snapshot, selectedJunk, _listView.InvalidateInventory)) return [];
            ActivityHistory.Current.Record(ReportActivity.RemoveLeftovers);

            var cleanupError = LoadingDialog.ShowDialog(MessageBoxes.DefaultOwner, Localisable.LoadingDialogTitleRemovingJunk, controller =>
            {
                var failures = new List<Exception>();
                var top = review.Actions.Count;
                var itemsRemoved = 0;

                foreach (var junkNode in review.Actions)
                {
                    controller.Report(itemsRemoved++, top, junkNode.GetDisplayName());
                    controller.CancellationToken.ThrowIfCancellationRequested();
                    try { review.Process(junkNode); }
                    catch (Exception ex) when (IsOperationFailure(ex))
                    {
                        failures.Add(new IOException(junkNode.GetDisplayName(), ex));
                    }
                }
                if (failures.Count > 0)
                    throw new AggregateException("Some selected items could not be removed.", failures);
                controller.CancellationToken.ThrowIfCancellationRequested();
            });
            if (mode == JunkSearchMode.Deep)
                LastDeepCleanup = UiText.Format(Localisable.DeepCleanupResult, review.Candidates.Count, review.RemovedCount);
            if (cleanupError != null && cleanupError is not OperationCanceledException)
                PremadeDialogs.GenericError(cleanupError);
            return review.VerifiedManualRemovals(targets);
        }

        // Never let one verified file suppress the review of unrelated suggestions.
        // An explicit automation preference can skip review only for an entirely
        // verified list where every type is enabled.
        internal static IJunkResult[]? DefaultCleanupSelection(IReadOnlyList<IJunkResult> verified,
            IReadOnlyList<IJunkResult> candidates, bool files, bool registry)
        {
            if (!files && !registry) return null;
            var selected = verified.Where(item => item switch
            {
                FileSystemJunk { Path: FileInfo } => files,
                RegistryKeyJunk and not RegistryValueJunk => registry,
                _ => false
            }).ToArray();
            return selected.Length == candidates.Count &&
                new HashSet<IJunkResult>(selected, ReferenceEqualityComparer.Instance).SetEquals(candidates)
                ? selected : null;
        }

        private static bool CheckRunningApps(Func<CancellationToken, RunningApplications.Instance[]> find)
        {
            RunningApplications.Instance[] running = [];
            var error = LoadingDialog.ShowDialog(MessageBoxes.DefaultOwner, Localisable.CheckingFileLocks,
                controller => running = find(controller.CancellationToken));
            if (error == null) return RunningApplications.Confirm(MessageBoxes.DefaultOwner, running);
            if (error is not OperationCanceledException) PremadeDialogs.GenericError(error);
            return false;
        }

        private static void ReportJunkProgress(LoadingProgress controller, ListGenerationProgress progress) =>
            controller.Report(progress.CurrentCount, progress.TotalCount, progress.Message,
                progress.Inner?.CurrentCount ?? 0, progress.Inner?.TotalCount ?? 0, progress.Inner?.Message);

        public void UninstallUsingMsi(MsiUninstallModes mode, IEnumerable<ApplicationUninstallerEntry> selected) =>
            Maintain(selected, mode);

        public void Modify(IEnumerable<ApplicationUninstallerEntry> selected) => Maintain(selected, null);

        private void Maintain(IEnumerable<ApplicationUninstallerEntry> selectedUninstallers, MsiUninstallModes? mode)
        {
            using var operation = TryBeginOperation();
            if (operation == null) return;
            try
            {
                _lockApplication(true);
                var results = selectedUninstallers.Take(2).ToList();
                if (results.Count != 1)
                {
                    MessageBoxes.CanSelectOnlyOneItemInfo();
                    return;
                }
                var selected = results[0];
                if (!_settings.AdvancedDisableProtection && selected.IsProtected)
                {
                    MessageBoxes.ProtectedItemError(selected.DisplayName);
                    return;
                }
                if (mode.HasValue && selected.BundleProviderKey.IsEmpty())
                {
                    MessageBoxes.UninstallMsiGuidMissing();
                    return;
                }
                if (!mode.HasValue && string.IsNullOrEmpty(selected.ModifyPath))
                {
                    MessageBoxes.ModifyCommandMissing();
                    return;
                }
                if (_settings.AdvancedSimulate) return;
                var inventory = _listView.AllUninstallers.ToArray();
                if (!CheckRunningApps(token => RunningApplications.Find([selected], inventory, true, token))) return;
                _listView.InvalidateInventory();
                try
                {
                    if (mode.HasValue) selected.UninstallUsingMsi(mode.Value, simulate: false);
                    else selected.Modify(simulate: false);
                }
                catch (Exception ex) when (IsOperationFailure(ex)) { PremadeDialogs.GenericError(ex); }
            }
            finally { FinishOperation(); }
        }

        public void UninstallFromDirectory()
        {
            var path = MessageBoxes.SelectFolder(Localisable.UninstallFromDirectory_FolderBrowse);
            if (!string.IsNullOrWhiteSpace(path)) UninstallFromDirectories(ApplicationTargets.Directories([path]));
        }

        internal void UninstallFromDirectories(ICollection<DirectoryInfo> directories)
        {
            if (!CanScan(_listView.RefreshRequired)) return;
            var source = _listView.Snapshot;
            var quietCommands = DesktopDiscoverySettings.Capture(_settings, null).GenerateQuietCommands;
            List<ApplicationUninstallerEntry>? apps = null;
            var error = LoadingDialog.ShowDialog(MessageBoxes.DefaultOwner, Localisable.UninstallFromDirectory_ScanningTitle,
                progress => apps = ApplicationTargets.Find(source, directories, quietCommands, progress.CancellationToken));
            if (error != null)
            {
                if (error is not null and not OperationCanceledException) PremadeDialogs.GenericError(error);
                return;
            }
            if (apps == null || apps.Count == 0)
            {
                MessageBoxes.UninstallFromDirectoryNothingFound();
                return;
            }
            RunUninstall(apps, quiet: false, pickedFrom: source);
        }

        internal void AskToSelfUninstall()
        {
            using var operation = TryBeginOperation();
            if (operation == null || _settings.AdvancedSimulate || !MessageBoxes.SelfUninstallQuestion()) return;
            try
            {
                using var uninstaller = Process.Start(Program.SelfUninstallCommand());
                if (uninstaller == null) throw new NoWayToUninstallException();
                Application.Exit();
            }
            catch (Exception ex) when (IsOperationFailure(ex)) { PremadeDialogs.GenericError(ex); }
        }

        internal static bool IsOperationFailure(Exception error) =>
            ExternalFailure.Deployment(error) || error is NotSendableException or InvalidDataException;

        private BulkUninstallConfiguration GetConfiguration(bool quiet, bool simulate)
        {
            return new BulkUninstallConfiguration(quiet, simulate, _settings.QuietRetryFailedOnce);
        }

        internal IDisposable? TryBeginOperation()
        {
            var operation = _operations.TryEnter();
            if (operation == null) MessageBoxes.UninstallAlreadyRunning();
            return operation;
        }

        private static void RunExternalCommands(string commands, LoadingProgress controller)
        {
            var lines = commands.SplitNewlines(StringSplitOptions.RemoveEmptyEntries);
            var failure = System.Text.CompositeFormat.Parse(Localisable.MessageBoxes_ExternalCommandFailed_Message);
            for (var i = 0; i < lines.Length; i++)
            {
                controller.CancellationToken.ThrowIfCancellationRequested();
                controller.Report(i, lines.Length);
                var line = lines[i];
                try
                {
                    var start = UninstallManager.ConfiguredCommand(line);
                    var exit = start.StartAndWait();
                    if (exit != 0) throw new IOException($"Exit code {exit}.");
                }
                catch (Exception ex) when (IsOperationFailure(ex))
                {
                    throw new IOException(string.Format(CultureInfo.CurrentCulture, failure, line)
                        + Localisable.MessageBoxes_Error_details + ex.Message, ex);
                }
            }
            controller.CancellationToken.ThrowIfCancellationRequested();
        }
    }
}
