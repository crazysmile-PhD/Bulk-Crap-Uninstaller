/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using BulkCrapUninstaller.Forms;
using BulkCrapUninstaller.Functions.ApplicationList;
using BulkCrapUninstaller.Functions.Tools;
using BulkCrapUninstaller.Properties;
using Klocman;
using Klocman.Extensions;
using Klocman.Forms;
using Klocman.Forms.Tools;
using Klocman.Native;
using Klocman.Tools;
using UninstallTools;
using UninstallTools.Factory;
using UninstallTools.Factory.InfoAdders;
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
        private readonly object _uninstallLock = new();
        private int _pendingDirectoryUninstallers;
        private bool _refreshAfterDirectoryExit;

        public readonly object PublicUninstallLock = new();

        private static readonly int MyProcessId = Environment.ProcessId;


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
            catch (Exception ex)
            {
                MessageBoxes.ExportFailed(ex.Message, null);
                return false;
            }
            return true;
        }

        private static string[] ProcessFilters(IEnumerable<ApplicationUninstallerEntry> entries) =>
            entries.SelectMany(e => new[] { e.InstallLocation, e.UninstallerLocation })
                .Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

        internal static int[] GetRelatedProcessIds(IEnumerable<ApplicationUninstallerEntry> entries, bool doNotKillSteam) =>
            GetRelatedProcessIds(ProcessFilters(entries), doNotKillSteam);

        private static bool CheckForRunningProcessesBeforeUninstall(IEnumerable<ApplicationUninstallerEntry> entries, bool doNotKillSteam) =>
            CheckForRunningProcesses(ProcessFilters(entries), doNotKillSteam);

        private static bool CheckForRunningProcessesBeforeCleanup(IEnumerable<IJunkResult> entries)
        {
            var filters = entries.OfType<FileSystemJunk>()
                .Select(x => x.Path.FullName)
                .Distinct().ToArray();

            return CheckForRunningProcesses(filters, false);
        }

        public static IEnumerable<ApplicationUninstallerEntry> GetApplicationsFromProcess(
            IEnumerable<ApplicationUninstallerEntry> allApplications, Process targetProcess)
        {
            if (targetProcess == null) throw new ArgumentNullException(nameof(targetProcess));
            if (targetProcess.MainModule?.FileName == null) throw new ArgumentException("MainModule is null");

            var mainFilename = targetProcess.MainModule.FileName;
            var programFileRoots = UninstallToolsGlobalConfig.CaptureProgramFileRoots(DesktopDiscoverySettings.CustomProgramFiles(Settings.Default));
            return allApplications.Where(app =>
                new ProcessPathFilter([app.InstallLocation, app.UninstallerLocation], programFileRoots).Matches(mainFilename));
        }

        internal static bool CheckForRunningProcesses(string[] filters, bool doNotKillSteam, Form parentForm = null)
        {
            var idsToCheck = GetRelatedProcessIds(filters, doNotKillSteam);

            if (idsToCheck.Length > 0)
            {
                if (!ProcessWaiter.ShowDialog(parentForm ?? MessageBoxes.DefaultOwner, idsToCheck.ToArray(), false))
                    return false;
            }

            return true;
        }

        private static int[] GetRelatedProcessIds(string[] filters, bool doNotKillSteam)
        {
            var programRoots = UninstallToolsGlobalConfig.CaptureProgramFileRoots(
                DesktopDiscoverySettings.CustomProgramFiles(Settings.Default));
            var paths = new ProcessPathFilter(filters, programRoots);
            if (paths.IsEmpty) return [];

            var system = Environment.GetFolderPath(Environment.SpecialFolder.System);
            var idsToCheck = new List<int>();
            foreach (var process in Process.GetProcesses())
            {
                using var handle = process;
                try
                {
                    if (process.Id == MyProcessId || process.HasExited) continue;
                    if (doNotKillSteam && process.ProcessName.Equals("steam", StringComparison.OrdinalIgnoreCase))
                        continue;

                    var main = process.MainModule?.FileName;
                    if (string.IsNullOrEmpty(main) || PathTools.IsFilesystemPathInsideBasePath(system, main, true))
                        continue;

                    if (paths.Matches(main) ||
                        process.Modules.Cast<ProcessModule>().Any(module => paths.Matches(module.FileName)))
                        idsToCheck.Add(process.Id);
                }
                catch (SystemException)
                {
                    // A process may exit or refuse access while we enumerate it.
                }
            }

            return idsToCheck.ToArray();
        }

        public void RunUninstall(IEnumerable<ApplicationUninstallerEntry> selectedUninstallers, bool quiet)
        {
            ActivityHistory.Current.Record(quiet ? ReportActivity.QuietUninstall : ReportActivity.Uninstall);
            if (!TryGetUninstallLock()) return;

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

                if (targetList.Any())
                {
                    _lockApplication(true);

                    IReadOnlyList<BulkUninstallEntry> taskEntries;

                    using (var wizard = new BeginUninstallTaskWizard())
                    {
                        wizard.Initialize(targetList, _listView.AllUninstallers.ToList(), quiet);

                        wizard.StartPosition = FormStartPosition.CenterParent;
                        if (wizard.ShowDialog(MessageBoxes.DefaultOwner) != DialogResult.OK || wizard.Results.Count == 0)
                            return;

                        taskEntries = wizard.Results;
                    }

                    var folders = taskEntries.Select(item => item.UninstallerEntry)
                        .Where(app => app.UninstallerKind == UninstallerType.SimpleDelete).ToList();
                    if (folders.Count > 0 && !CanScan(false)) return;
                    if (!_listView.Snapshot.CanRemoveFolders(folders))
                    {
                        MessageBoxes.ProtectedItemError(string.Join(Environment.NewLine, folders.Select(app => app.InstallLocation)));
                        return;
                    }

                    _visibleCallback(false);
                    _listView.InvalidateInventory();

                    if (_settings.MessagesRestorePoints != YesNoAsk.No)
                    {
                        try
                        {
                            SystemRestore.BeginSysRestore(taskEntries.Count, true);
                        }
                        catch (Exception exception)
                        {
                            PremadeDialogs.GenericError(exception);
                        }
                    }

                    if (_settings.ExternalEnable && _settings.ExternalPreCommands.IsNotEmpty())
                    {
                        var error = LoadingDialog.ShowDialog(
                            MessageBoxes.DefaultOwner, Localisable.LoadingDialogTitlePreUninstallCommands,
                            controller => RunExternalCommands(_settings.ExternalPreCommands, controller), waitForWorkOnCancel: true);
                        if (error != null)
                        {
                            if (error is not OperationCanceledException) PremadeDialogs.GenericError(error);
                            return;
                        }
                    }

                    var status = UninstallManager.CreateBulkUninstallTask(taskEntries, GetConfiguration(taskEntries.Any(entry => entry.IsSilentPossible)));
                    status.OneLoudLimit = _settings.UninstallConcurrentOneLoud;
                    status.ConcurrentUninstallerCount = _settings.UninstallConcurrency
                        ? _settings.UninstallConcurrentMaxCount
                        : 1;
                    status.Start();

                    // A target can carry precomputed Chocolatey or Scoop items into several reviews.
                    var attempted = new BatchCleanupHistory();
                    UninstallProgressWindow.ShowUninstallDialog(status, entries => ReviewDuringUninstall(status, entries, attempted));

                    // Disposing a progress window can mark the task as finished during an abort.
                    if (!status.Finished) return;
                    if (!status.Aborted && !status.AllUninstallersList.Any(x => x.IsRunning))
                        OfferCleanup(status.AllUninstallersList, attempted);

                    if (_settings.ExternalEnable && _settings.ExternalPostCommands.IsNotEmpty())
                    {
                        _listView.InvalidateInventory();
                        LoadingDialog.ShowDialog(
                            MessageBoxes.DefaultOwner, Localisable.LoadingDialogTitlePostUninstallCommands,
                            controller => RunExternalCommands(_settings.ExternalPostCommands, controller), waitForWorkOnCancel: true);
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
                try { SystemRestore.EndSysRestore(); }
                finally { FinishOperation(true); }
            }
        }

        private void FinishOperation(bool showMainWindow = false)
        {
            ReleaseUninstallLock();
            _lockApplication(false);
            if (showMainWindow) _visibleCallback(true);
            if (_listView.RefreshRequired) _listView.InitiateListRefresh();
        }

        private bool CanScan(bool refresh)
        {
            if (_pendingDirectoryUninstallers != 0)
            {
                MessageBoxes.UninstallAlreadyRunning();
                return false;
            }
            if (_refreshAfterDirectoryExit)
            {
                refresh = true;
                _refreshAfterDirectoryExit = false;
            }
            if (refresh) return _listView.RefreshForCleanup();
            if (_listView.Snapshot.CanClean && _listView.HasCurrentSources)
                return true;
            MessageBoxes.IncompleteScan(true, _listView.Snapshot.Warnings);
            return false;
        }

        private void OfferCleanup(IEnumerable<BulkUninstallEntry> task, BatchCleanupHistory attempted)
        {
            var targets = task.Where(CanReviewWithoutVendorConfirmation).ToList();
            var vendorEntries = task.Where(RequiresVendorConfirmation).ToList();
            if (targets.Count == 0 && vendorEntries.Count == 0) return;
            if (!MessageBoxes.LookForJunkQuestion()) return;
            if (vendorEntries.Count > 0 && MessageBoxes.ConfirmVendorCleanup(vendorEntries))
                targets.AddRange(vendorEntries);
            if (targets.Count > 0 && CanScan(true))
                ReviewJunk(targets.Select(item => item.UninstallerEntry).ToArray(), attempted: attempted);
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

        internal static bool RequiresVendorConfirmation(BulkUninstallEntry entry) =>
            (entry.UninstallerEntry.UninstallerKind is UninstallerType.Steam or UninstallerType.Oculus) &&
            (entry.CurrentStatus is UninstallStatus.Unconfirmed or UninstallStatus.Completed);

        internal static bool CanReviewWithoutVendorConfirmation(BulkUninstallEntry entry) =>
            !entry.UninstallerEntry.IsProtected &&
            entry.UninstallerEntry.UninstallerKind is not (UninstallerType.Steam or UninstallerType.Oculus) &&
            (entry.CurrentStatus == UninstallStatus.Completed ||
             (entry.CurrentStatus == UninstallStatus.Skipped && entry.UninstallerEntry.IsRegistryKeyDefinitelyMissing()));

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
            if (!TryGetUninstallLock()) return;
            try
            {
                _lockApplication(true);
                var selected = selectedUninstallers.ToArray();
                if (selected.Length == 0 || !CanScan(false)) return;
                ReviewJunk(selected, excludeSelected ? _listView.AllUninstallers.Except(selected) : null);
            }
            finally { FinishOperation(); }
        }

        public void SearchForAndRemoveProgramFilesJunk()
        {
            if (!TryGetUninstallLock()) return;
            try
            {
                _lockApplication(true);
                if (CanScan(false)) ReviewJunk([], scanOrphans: true);
            }
            catch (ObjectDisposedException) { }
            finally { FinishOperation(); }
        }

        private IReadOnlyCollection<ApplicationUninstallerEntry> ReviewJunk(IReadOnlyCollection<ApplicationUninstallerEntry> targets,
            IEnumerable<ApplicationUninstallerEntry> context = null, bool scanOrphans = false,
            BatchCleanupHistory attempted = null)
        {
            var snapshot = _listView.Snapshot;
            if (!snapshot.CanClean || (!scanOrphans && targets.Count == 0)) return [];
            ActivityHistory.Current.Record(ReportActivity.ReviewLeftovers);
            var inventory = (context ?? snapshot.Entries).ToList();
            var customDirectories = snapshot.CustomProgramFiles;
            CleanupReview review = null;
            var error = LoadingDialog.ShowDialog(Form.ActiveForm ?? MessageBoxes.DefaultOwner,
                Localisable.LoadingDialogTitleLookingForJunk, controller =>
                {
                    if (!scanOrphans) controller.SetSubProgressVisible(true);
                    review = new CleanupReview(snapshot, reportError => scanOrphans
                        ? JunkManager.FindProgramFilesJunk(inventory, customDirectories, reportError)
                        : JunkManager.FindJunk(targets, inventory, x => ReportJunkProgress(controller, x),
                            UninstallToolsGlobalConfig.CaptureProgramFileRoots(customDirectories), reportError), attempted);
                    if (controller.Abort) throw new OperationCanceledException();
                }, waitForWorkOnCancel: true);

            if (error != null || review == null)
            {
                if (error is not OperationCanceledException) PremadeDialogs.GenericError(error);
                return [];
            }

            var complete = review.CanDelete(_listView.Snapshot);
            if (!complete) MessageBoxes.IncompleteScan(false, review.Warnings);
            if (!review.ShouldPreview(_settings.MessagesShowAllBadJunk))
            {
                if (complete) MessageBoxes.NoJunkFoundInfo();
                return [];
            }

            using (var junkWindow = new JunkRemoveWindow(review.Candidates, complete))
            {
                if (junkWindow.ShowDialog() != DialogResult.OK || !review.CanDelete(_listView.Snapshot)) return [];
                var selectedJunk = junkWindow.SelectedJunk.ToList();
                if (selectedJunk.Count == 0 || !CheckForRunningProcessesBeforeCleanup(selectedJunk)) return [];
                if (!review.TryBeginRemoval(_listView.Snapshot, selectedJunk, _listView.InvalidateInventory)) return [];
                ActivityHistory.Current.Record(ReportActivity.RemoveLeftovers);

                var cleanupError = LoadingDialog.ShowDialog(MessageBoxes.DefaultOwner, Localisable.LoadingDialogTitleRemovingJunk, controller =>
                {
                    var failures = new List<Exception>();
                    var top = review.Actions.Count;
                    controller.SetMaximum(top);
                    var itemsRemoved = 0;

                    foreach (var junkNode in review.Actions)
                    {
                        if (controller.Abort) throw new OperationCanceledException();
                        controller.SetProgress(itemsRemoved++);

                        if (_settings.AdvancedSimulate)
                        {
                            Thread.Sleep(100);
                        }
                        else
                        {
                            try
                            {
                                review.Process(junkNode);
                            }
                            catch (OperationCanceledException) { throw; }
                            catch (Exception ex)
                            {
                                failures.Add(new IOException(junkNode.GetDisplayName(), ex));
                            }
                        }
                    }
                    if (failures.Count > 0)
                        throw new AggregateException("Some selected items could not be removed.", failures);
                    if (controller.Abort) throw new OperationCanceledException();
                }, waitForWorkOnCancel: true);
                if (cleanupError != null && cleanupError is not OperationCanceledException)
                    PremadeDialogs.GenericError(cleanupError);
                return review.VerifiedManualRemovals(targets);
            }
        }

        private static void ReportJunkProgress(LoadingDialogInterface controller, ListGenerationProgress progress)
        {
            if (controller.Abort) throw new OperationCanceledException();
            controller.SetMaximum(progress.TotalCount <= 1 ? -1 : progress.TotalCount);
            if (progress.TotalCount > 1) controller.SetProgress(progress.CurrentCount, progress.Message);
            controller.SetSubMaximum(progress.Inner?.TotalCount ?? -1);
            controller.SetSubProgress(progress.Inner?.CurrentCount ?? 0, progress.Inner?.Message ?? string.Empty);
        }

        public void UninstallUsingMsi(MsiUninstallModes mode, IEnumerable<ApplicationUninstallerEntry> selected) =>
            Maintain(selected, mode);

        public void Modify(IEnumerable<ApplicationUninstallerEntry> selected) => Maintain(selected, null);

        private void Maintain(IEnumerable<ApplicationUninstallerEntry> selectedUninstallers, MsiUninstallModes? mode)
        {
            if (!TryGetUninstallLock()) return;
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
                if (!CheckForRunningProcessesBeforeUninstall(new[] { selected }, true)) return;
                _listView.InvalidateInventory();
                try
                {
                    if (mode.HasValue) selected.UninstallUsingMsi(mode.Value, _settings.AdvancedSimulate);
                    else selected.Modify(_settings.AdvancedSimulate);
                }
                catch (Exception ex) { PremadeDialogs.GenericError(ex); }
            }
            finally { FinishOperation(); }
        }

        public void UninstallFromDirectory()
        {
            if (!TryGetUninstallLock()) return;
            try
            {
                var result = MessageBoxes.SelectFolder(Localisable.UninstallFromDirectory_FolderBrowse);
                if (result == null) return;

                var inventory = _listView.Snapshot.Entries;
                var items = new List<ApplicationUninstallerEntry>();
                var error = LoadingDialog.ShowDialog(MessageBoxes.DefaultOwner, Localisable.UninstallFromDirectory_ScanningTitle,
                    controller =>
                    {
                        items.AddRange(DirectoryFactory.TryCreateFromDirectory(new DirectoryInfo(result), Array.Empty<string>()));
                        if (controller.Abort) throw new OperationCanceledException();
                    }, waitForWorkOnCancel: true);
                if (error != null)
                {
                    if (error is not OperationCanceledException) PremadeDialogs.GenericError(error);
                    return;
                }

                if (items.Count == 0)
                    items.AddRange(inventory.Where(x => PathTools.PathsEqual(result, x.InstallLocation)));
                if (items.Count == 0)
                {
                    MessageBoxes.UninstallFromDirectoryNothingFound();
                    return;
                }

                var stillRunning = false;
                bool RunIfConfirmed(ApplicationUninstallerEntry entry)
                {
                    if (!entry.UninstallPossible || entry.UninstallerKind == UninstallerType.SimpleDelete ||
                        !MessageBoxes.UninstallFromDirectoryUninstallerFound(entry.DisplayName, entry.UninstallString))
                        return false;

                    _listView.InvalidateInventory();
                    try
                    {
                        var process = entry.RunUninstaller(false, _settings.AdvancedSimulate);
                        if (process == null) stillRunning |= !_settings.AdvancedSimulate;
                        else
                        {
                            try
                            {
                                if (!process.WaitForExit(60000))
                                {
                                    stillRunning = true;
                                    _ = WaitForDirectoryExit(process);
                                    process = null; // The asynchronous wait owns the handle.
                                }
                            }
                            finally { process?.Dispose(); }
                        }
                    }
                    catch (Exception ex)
                    {
                        stillRunning = true;
                        PremadeDialogs.GenericError(ex);
                    }
                    return true;
                }

                foreach (var item in items.ToArray())
                {
                    if (RunIfConfirmed(item))
                    {
                        items.Remove(item);
                        continue;
                    }
                    var found = inventory.Where(x => PathTools.PathsEqual(item.InstallLocation, x.InstallLocation)).ToList();
                    if (found.Count == 0) continue;
                    items.Remove(item);
                    foreach (var entry in found)
                        if (!RunIfConfirmed(entry)) items.Add(entry);
                }

                if (items.Count == 0) return;
                if (stillRunning)
                {
                    MessageBoxes.UninstallAlreadyRunning();
                    return;
                }
                _lockApplication(true);
                if (!CanScan(_listView.RefreshRequired)) return;
                ReviewJunk(items.Select(_listView.Snapshot.ResolveManualTarget).Distinct().ToArray());
            }
            finally { FinishOperation(); }
        }

        // Do not trust a refresh taken while a directory uninstaller was still running.
        private async Task WaitForDirectoryExit(Process process)
        {
            _pendingDirectoryUninstallers++;
            try { await process.WaitForExitAsync(); }
            catch (SystemException ex) { Trace.WriteLine(ex); }
            finally
            {
                process.Dispose();
                _pendingDirectoryUninstallers--;
                _refreshAfterDirectoryExit = true;
            }
        }

        internal void AskToSelfUninstall()
        {
            if (MessageBoxes.SelfUninstallQuestion())
            {
                if (!TryGetUninstallLock()) return;

                try
                {
                    var fullPath = MessageBoxes.GetBundledFilePath("unins000.exe");
                    if (fullPath != null)
                    {
                        Process.Start(fullPath);
                        Environment.Exit(0);
                    }
                }
                catch (Exception ex)
                {
                    PremadeDialogs.GenericError(ex);
                }
                finally
                {
                    ReleaseUninstallLock();
                }
            }
        }

        private BulkUninstallConfiguration GetConfiguration(bool quiet)
        {
            return new BulkUninstallConfiguration(_settings.AdvancedDisableProtection, quiet, _settings.AdvancedSimulate,
                _settings.QuietAutoKillStuck, _settings.QuietRetryFailedOnce, new AutomationDaemonOptions
                {
                    Enabled = _settings.QuietUseDaemon,
                    HelperExists = UninstallToolsGlobalConfig.UninstallerAutomatizerExists,
                    HelperPath = UninstallToolsGlobalConfig.UninstallerAutomatizerPath
                });
        }

        private void ReleaseUninstallLock()
        {
            Monitor.Exit(PublicUninstallLock);
            Monitor.Exit(_uninstallLock);
        }

        private static void RunExternalCommands(string commands, LoadingDialogInterface controller)
        {
            var lines = commands.SplitNewlines(StringSplitOptions.RemoveEmptyEntries);
            controller.SetMaximum(lines.Length);

            for (var i = 0; i < lines.Length; i++)
            {
                if (controller.Abort) throw new OperationCanceledException();
                controller.SetProgress(i);

                var line = lines[i];
                try
                {
                    var filename = ProcessTools.SeparateArgsFromCommand(line);
                    filename.FileName = Path.GetFullPath(filename.FileName);
                    if (!File.Exists(filename.FileName))
                        throw new IOException(Localisable.Error_FileNotFound);
                    filename.ToProcessStartInfo().StartAndWait();
                }
                catch (Exception ex)
                {
                    MessageBox.Show(string.Format(Localisable.MessageBoxes_ExternalCommandFailed_Message, line)
                                    + Localisable.MessageBoxes_Error_details + ex.Message,
                        Localisable.MessageBoxes_ExternalCommandFailed_Title,
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }





        private bool TryGetUninstallLock()
        {
            if (Monitor.TryEnter(_uninstallLock))
            {
                Monitor.Enter(PublicUninstallLock);
                return true;
            }

            MessageBoxes.UninstallAlreadyRunning();
            return false;
        }

        public static ICollection<ApplicationUninstallerEntry> GetApplicationsFromDirectories(
            IEnumerable<ApplicationUninstallerEntry> allUninstallers, ICollection<DirectoryInfo> results)
        {
            var output = new List<ApplicationUninstallerEntry>();
            var processed = new List<DirectoryInfo>();
            foreach (var dir in results.Distinct(PathTools.PathsEqual).OrderBy(x => x.FullName))
            {
                if (processed.Any(x => x.FullName.Contains(dir.FullName, StringComparison.InvariantCultureIgnoreCase)))
                    continue;

                processed.Add(dir);
            }

            var exceptions = allUninstallers.Where(x => x.InstallLocation != null).ToList();

            var discoveryOptions = DesktopDiscoverySettings.Capture(Settings.Default, null);
            var infoAdder = new InfoAdderManager(discoveryOptions.Automation);
            var customProgramFiles = discoveryOptions.CustomProgramFiles;
            foreach (var dir in processed)
            {
                var items = exceptions.Where(
                    x => x.InstallLocation.Contains(dir.FullName, StringComparison.InvariantCultureIgnoreCase))
                    .ToList();

                if (items.Count > 0)
                {
                    output.AddRange(items);
                    continue;
                }

                var res = DirectoryFactory.TryCreateFromDirectory(dir, exceptions, customProgramFiles).ToList();
                if (res.Count == 0)
                {
                    MessageBox.Show(
                        string.Format(Localisable.Uninstaller_GetApplicationsFromDirectories_NothingFound_Message,
                            dir.FullName), Localisable.Uninstaller_GetApplicationsFromDirectories_NothingFound_Title,
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    continue;
                }

                foreach (var result in res)
                {
                    infoAdder.AddMissingInformation(result);
                    output.Add(result);
                }
            }

            return output;
        }
    }
}
