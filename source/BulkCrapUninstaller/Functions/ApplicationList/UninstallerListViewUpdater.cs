#nullable enable annotations
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using ModelList;
using BulkCrapUninstaller.Forms;
using BulkCrapUninstaller.Properties;
using Klocman.Binding.Settings;
using Klocman;
using Klocman.Extensions;
using Klocman.Forms;
using Klocman.Forms.Tools;
using Klocman.IO;
using Klocman.Tools;
using UninstallTools;
using BulkCrapUninstaller.Controls.Filtering;
using UninstallTools.Factory;
using UninstallTools.Startup;

namespace BulkCrapUninstaller.Functions.ApplicationList
{
    internal class UninstallerListViewUpdater : IDisposable
    {
        private readonly UninstallerIconGetter _iconGetter;
        private readonly ModelListView<ApplicationUninstallerEntry> _listView;
        private readonly MainWindow _reference;
        private readonly CustomNotesManager _notes;
        readonly SettingBinder<Settings> _settings = Settings.Default.SettingBinder;
        private bool _firstRefresh = true;
        private bool _listRefreshIsRunning;

        internal UninstallerListViewUpdater(MainWindow reference, CustomNotesManager notes)
        {
            _reference = reference;
            _notes = notes ?? throw new ArgumentNullException(nameof(notes));
            _listView = reference.uninstallerObjectListView;

            _iconGetter = new UninstallerIconGetter();
            _reference.olvColumnDisplayName.ImageIndexFor = _iconGetter.ColumnImageGetter;

            _settings.Subscribe((x, y) =>
            {
                if (CheckIsAppDisposed()) return;

                if (!_firstRefresh)
                    _listView.RefreshObjects(AllUninstallers.Where(u => !u.IsValid).ToList());
            }, x => x.AdvancedTestInvalid, this);

            _settings.Subscribe((x, y) =>
            {
                if (CheckIsAppDisposed()) return;

                if (!_firstRefresh)
                    _listView.Rebuild();
            }, x => x.AdvancedDisplayOrphans, this);

        }

        internal InventorySnapshot Snapshot { get; private set; } = InventorySnapshot.Empty;
        internal bool RefreshRequired { get; private set; }
        internal bool HasCurrentSources => Snapshot.Matches(DesktopDiscoverySettings.Capture(_settings.Settings, null));
        public IEnumerable<ApplicationUninstallerEntry> AllUninstallers => Snapshot.Entries;

        internal void InvalidateInventory()
        {
            _reference.StopInventoryReaders();
            Snapshot = InventorySnapshot.Empty;
            RefreshRequired = true;
        }

        public IEnumerable<ApplicationUninstallerEntry> FilteredUninstallers
            =>
                (Snapshot == InventorySnapshot.Empty || CheckIsAppDisposed())
                    ? AllUninstallers
                    : _listView.FilteredObjects;

        public bool FirstRefreshCompleted => !_firstRefresh;

        public bool ListRefreshIsRunning
        {
            get { return _listRefreshIsRunning; }
            private set
            {
                if (value != _listRefreshIsRunning)
                {
                    _listRefreshIsRunning = value;
                    ListRefreshIsRunningChanged?.Invoke(this, new ListRefreshEventArgs(value, !FirstRefreshCompleted));
                }
            }
        }

        public int SelectedUninstallerCount => Snapshot == InventorySnapshot.Empty ? 0 : _listView.RowChecks
            ? _listView.CheckedObjects.Count
            : _listView.SelectedObjects.Count;

        public IEnumerable<ApplicationUninstallerEntry> SelectedUninstallers => Snapshot == InventorySnapshot.Empty ? [] : _listView.RowChecks
            ? _listView.CheckedObjects
            : _listView.SelectedObjects;

        public void Dispose()
        {
            _iconGetter?.Dispose();
        }

        public event EventHandler<ListRefreshEventArgs>? ListRefreshIsRunningChanged;

        private void ChangeSelection(IEnumerable<ApplicationUninstallerEntry> newSelection)
        {
            _listView.BeginUpdate();

            var items = newSelection.ToList();
            if (_listView.RowChecks)
                _listView.SetChecks(items);
            _listView.SelectObjects(items);

            _listView.EndUpdate();
            _listView.Refresh();
            _listView.Focus();
        }

        public bool CheckIsAppDisposed()
        {
            return _listView.IsDisposed || _listView.Disposing
                   || _reference.IsDisposed || _reference.Disposing;
        }

        public void DeselectAllItems(object? sender, EventArgs e)
        {
            ChangeSelection([]);
        }

        public FileSize GetFilteredSize()
        {
            return FileSize.SumFileSizes(FilteredUninstallers.Select(static x => x.EstimatedSize));
        }

        public FileSize GetSelectedSize()
        {
            return FileSize.SumFileSizes(SelectedUninstallers.Select(static x => x.EstimatedSize));
        }

        public void InitiateListRefresh() => RefreshInventory(false);

        internal bool RefreshForCleanup()
        {
            if (!RefreshInventory(true)) return false;
            if (Snapshot.CanClean && HasCurrentSources) return true;
            MessageBoxes.IncompleteScan(true, Snapshot.Warnings);
            return false;
        }

        private bool RefreshInventory(bool waitForCompletion)
        {
            ActivityHistory.Current.Record(ReportActivity.Scan);
            if (ListRefreshIsRunning || CheckIsAppDisposed()) return false;
            Snapshot = InventorySnapshot.Empty;
            RefreshRequired = false;
            ListRefreshIsRunning = true;
            if (!waitForCompletion) _reference.LockApplication(true);

            var list = _listView;
            list.SuspendLayout();
            PendingInventory result = default;
            void Discover(LoadingProgress controller) => result = ListRefreshThread(controller);

            void Finish(Exception? error)
            {
                if (CheckIsAppDisposed()) return;
                try
                {
                    Snapshot = result.Publish(error, RefreshRequired, PremadeDialogs.GenericError);
                    ActivityHistory.Current.Record(Snapshot.Complete ? ReportActivity.ScanComplete : ReportActivity.ScanIncomplete);
                    if (Snapshot != InventorySnapshot.Empty)
                    {
                        var previous = list.RowImages;
                        list.RowImages = _iconGetter.IconList;
                        if (previous != list.RowImages) previous?.Dispose();
                    }

                    list.SetObjects(Snapshot.Entries);
                }
                catch
                {
                    InvalidateInventory();
                    throw;
                }
                finally
                {
                    list.ResumeLayout();
                    if (!waitForCompletion)
                    {
                        list.Focus();
                        _reference.LockApplication(false);
                    }
                    ListRefreshIsRunning = false;
                    _firstRefresh = false;
                }

                if (error != null && error is not OperationCanceledException)
                    PremadeDialogs.GenericError(error);
                else if (!waitForCompletion && Snapshot.Warnings.Count > 0)
                    MessageBoxes.IncompleteScan(true, Snapshot.Warnings);
            }

            if (waitForCompletion)
            {
                var error = LoadingDialog.ShowDialog(Form.ActiveForm ?? _reference,
                    Localisable.LoadingDialogTitlePopulatingList, Discover);
                Finish(error);
                return error == null;
            }

            var dialog = LoadingDialog.Show(_reference, Localisable.LoadingDialogTitlePopulatingList,
                Discover);
            dialog.FormClosed += (_, args) =>
            {
                if (args.CloseReason is CloseReason.WindowsShutDown or CloseReason.ApplicationExitCall
                    or CloseReason.FormOwnerClosing or CloseReason.TaskManagerClosing) return;
                Finish(dialog.Error);
            };
            return true;
        }

        public void InvertSelectedItems(object? sender, EventArgs e)
        {
            var selected = SelectedUninstallers;
            var inverted = FilteredUninstallers.Except<ApplicationUninstallerEntry>(selected, ReferenceEqualityComparer.Instance);
            ChangeSelection(inverted);
        }

        internal readonly record struct PendingInventory(InventorySnapshot? Inventory, CustomNotesManager.NoteTransferSession? Transfers)
        {
            internal InventorySnapshot Publish(Exception? error, bool invalidated, Action<Exception> reportNoteError)
            {
                var accepted = InventorySnapshot.ForPublication(Inventory, error, invalidated);
                if (accepted != InventorySnapshot.Empty)
                    Transfers?.Apply(accepted.Entries, reportNoteError, CancellationToken.None);
                return accepted;
            }
        }

        internal static int IncludingIconStep(ListGenerationProgress stage) => stage.TotalCount + 1;

        private PendingInventory ListRefreshThread(LoadingProgress dialogInterface)
        {
            var progressMax = 0;
            var options = DesktopDiscoverySettings.Capture(_settings.Settings, Program.AppInfoCache.Capture(), _notes,
                PremadeDialogs.GenericError);
            void ReportProgress(ListGenerationProgress x)
            {
                progressMax = IncludingIconStep(x);
                dialogInterface.Report(x.CurrentCount, progressMax, x.Message,
                    x.Inner?.CurrentCount ?? 0, x.Inner?.TotalCount ?? 0, x.Inner?.Message);
            }

            CustomNotesManager.NoteTransferSession? transfers = null;
            var snapshot = InventorySnapshot.Discover(options, Program.AssemblyLocation.FullName, reportError =>
            {
                var entries = ApplicationUninstallerFactory.DiscoverEntries(ReportProgress, options,
                    ApplicationUninstallerFactory.CreateDefaultIndependentFactories(options), reportError,
                    dialogInterface.CancellationToken, out transfers);
                if (Program.IsInstalled)
                    entries.RemoveAll(x => Guid.TryParse(x.RegistryKeyName, out var product) && product == Program.InstalledProduct);
                return entries;
            });
            dialogInterface.Report(progressMax, progressMax, Localisable.Progress_Finishing,
                detail: Localisable.Progress_Finishing_Icons);
            try
            {
                _iconGetter.UpdateIconList(snapshot.Entries);
            }
            catch (Exception ex) when (ExternalFailure.Deployment(ex) || ex is System.Runtime.InteropServices.ExternalException)
            {
                Console.WriteLine(ex);
            }

            dialogInterface.CancellationToken.ThrowIfCancellationRequested();
            return new PendingInventory(snapshot, transfers);
        }

        internal void ReassignStartupEntries(bool refreshListView, IEnumerable<StartupEntryBase> items)
        {
            ApplicationUninstallerFactory.AttachStartupEntries(AllUninstallers, items,
                UninstallToolsGlobalConfig.CaptureProgramFileRoots(DesktopDiscoverySettings.CustomProgramFiles(_settings.Settings)));

            if (refreshListView)
                RefreshList();
        }

        public void RefreshList()
        {
            if (CheckIsAppDisposed())
                return;

            _listView.Rebuild();

        }

        public void SelectAllItems(object? sender, EventArgs e)
        {
            ChangeSelection(FilteredUninstallers);
        }

        public bool SelectItemFromKeystroke(Keys keyCode)
        {
            var keyName = keyCode.ToLetterOrNumberString();

            if (keyName != null)
            {
                var selectedObj =
                    FilteredUninstallers.FirstOrDefault(
                        x => x.DisplayName.StartsWith(keyName, StringComparison.InvariantCultureIgnoreCase));

                _listView.SelectObjects([]);

                if (selectedObj != null)
                {
                    _listView.SelectObjects([selectedObj]);
                    _listView.EnsureModelVisible(selectedObj);

                    return true;
                }
            }
            return false;
        }

        internal sealed class ListRefreshEventArgs : EventArgs
        {
            public ListRefreshEventArgs(bool refreshIsRunning, bool firstRefresh)
            {
                RefreshIsRunning = refreshIsRunning;
                FirstRefresh = firstRefresh;
            }

            public bool FirstRefresh { get; }

            public bool RefreshIsRunning { get; }
        }
    }
}
