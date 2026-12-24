/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using BrightIdeasSoftware;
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
        private readonly TypedObjectListView<ApplicationUninstallerEntry> _listView;
        private readonly MainWindow _reference;
        private readonly CustomNotesManager _notes;
        readonly SettingBinder<Settings> _settings = Settings.Default.SettingBinder;
        private bool _firstRefresh = true;
        private bool _listRefreshIsRunning;

        internal UninstallerListViewUpdater(MainWindow reference, CustomNotesManager notes)
        {
            _reference = reference;
            _notes = notes ?? throw new ArgumentNullException(nameof(notes));
            _listView = new TypedObjectListView<ApplicationUninstallerEntry>(reference.uninstallerObjectListView);

            _iconGetter = new UninstallerIconGetter();
            _reference.olvColumnDisplayName.ImageGetter = _iconGetter.ColumnImageGetter;


            _settings.Subscribe((x, y) =>
            {
                if (CheckIsAppDisposed()) return;

                if (!_firstRefresh)
                    _listView.ListView.RefreshObjects(AllUninstallers.Where(u => !u.IsValid).ToList());
            }, x => x.AdvancedTestInvalid, this);


            _settings.Subscribe((x, y) =>
            {
                if (CheckIsAppDisposed()) return;

                if (!_firstRefresh)
                    _listView.ListView.UpdateColumnFiltering();
            }, x => x.AdvancedDisplayOrphans, this);

        }

        internal InventorySnapshot Snapshot { get; private set; } = InventorySnapshot.Empty;
        internal bool RefreshRequired { get; private set; }
        internal bool HasCurrentSources => Snapshot.Matches(DesktopDiscoverySettings.Capture(_settings.Settings, null));
        public IEnumerable<ApplicationUninstallerEntry> AllUninstallers => Snapshot.Entries;

        internal void InvalidateInventory()
        {
            Snapshot = InventorySnapshot.Empty;
            RefreshRequired = true;
        }

        public IEnumerable<ApplicationUninstallerEntry> FilteredUninstallers
            =>
                (Snapshot == InventorySnapshot.Empty || CheckIsAppDisposed())
                    ? AllUninstallers
                    : _listView.ListView.FilteredObjects.Cast<ApplicationUninstallerEntry>();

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




        public int SelectedUninstallerCount => Snapshot == InventorySnapshot.Empty ? 0 : _listView.ListView.CheckBoxes
            ? _listView.CheckedObjects.Count
            : _listView.SelectedObjects.Count;

        public IEnumerable<ApplicationUninstallerEntry> SelectedUninstallers => Snapshot == InventorySnapshot.Empty ? [] : _listView.ListView.CheckBoxes
            ? _listView.ListView.GetAllObjectsWithMappedCheckState(CheckState.Checked).Cast<ApplicationUninstallerEntry>().Where(e => e != null && AllUninstallers.Contains(e))
            : _listView.SelectedObjects.Where(e => e != null);

        public void Dispose()
        {
            _iconGetter?.Dispose();
        }

        public event EventHandler<ListRefreshEventArgs> ListRefreshIsRunningChanged;

        private void ChangeSelection(IEnumerable<ApplicationUninstallerEntry> newSelection)
        {
            _listView.ListView.BeginUpdate();

            var items = newSelection.ToList();
            if (_listView.ListView.CheckBoxes)
                _listView.ListView.CheckedObjects = items;
            _listView.ListView.SelectedObjects = items;

            _listView.ListView.EndUpdate();
            _listView.ListView.Refresh();
            _listView.ListView.Focus();
        }

        public bool CheckIsAppDisposed()
        {
            return _listView.ListView.IsDisposed || _listView.ListView.Disposing
                   || _reference.IsDisposed || _reference.Disposing;
        }

        public void DeselectAllItems(object sender, EventArgs e)
        {
            var selected = _listView.ListView.CheckBoxes ? _listView.CheckedObjects : _listView.SelectedObjects;
            var subtracted = selected.Except(FilteredUninstallers);
            ChangeSelection(subtracted);
        }




        public FileSize GetFilteredSize()
        {
            return FilteredUninstallers.Select(x => x.EstimatedSize).DefaultIfEmpty(FileSize.Empty)
                .Aggregate((size1, size2) => size1 + size2);
        }





        public FileSize GetSelectedSize()
        {
            return SelectedUninstallers.Select(x => x.EstimatedSize).DefaultIfEmpty(FileSize.Empty)
                .Aggregate((size1, size2) => size1 + size2);
        }

        public void InitiateListRefresh() => RefreshInventory(false);

        // A cleanup prompt must wait for a new inventory while the outer operation keeps the UI locked.
        internal bool RefreshForCleanup()
        {
            // Cancellation is already handled by the loading dialog. Do not warn twice on failure.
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

            var list = _listView.ListView;
            list.SuspendLayout();
            list.BeginUpdate();
            InventorySnapshot result = null;
            void Discover(LoadingDialogInterface controller) => result = ListRefreshThread(controller);

            void Finish(Exception error)
            {
                if (CheckIsAppDisposed()) return;
                try
                {
                    Snapshot = InventorySnapshot.ForPublication(result, error, RefreshRequired);
                    ActivityHistory.Current.Record(Snapshot.Complete ? ReportActivity.ScanComplete : ReportActivity.ScanIncomplete);
                    if (Snapshot != InventorySnapshot.Empty)
                    {
                        var previous = list.SmallImageList;
                        list.SmallImageList = _iconGetter.IconList;
                        if (previous != list.SmallImageList) previous?.Dispose();
                    }

                    // A cancelled or failed refresh must also remove the old selection and filtered rows.
                    list.SetObjects(Snapshot.Entries);
                }
                catch
                {
                    InvalidateInventory();
                    throw;
                }
                finally
                {
                    list.EndUpdate();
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
                    Localisable.LoadingDialogTitlePopulatingList, Discover, waitForWorkOnCancel: true);
                Finish(error);
                return error == null;
            }

            var dialog = LoadingDialog.Show(_reference, Localisable.LoadingDialogTitlePopulatingList,
                Discover, new Point(-35, -35), ContentAlignment.BottomRight);
            dialog.FormClosed += (_, args) =>
            {
                if (args.CloseReason is CloseReason.WindowsShutDown or CloseReason.ApplicationExitCall
                    or CloseReason.FormOwnerClosing or CloseReason.TaskManagerClosing) return;
                Finish(dialog.Error);
            };
            dialog.StartWork(waitForWorkOnCancel: true);
            return true;
        }

        public void InvertSelectedItems(object sender, EventArgs e)
        {
            var selected = _listView.ListView.CheckBoxes ? _listView.CheckedObjects : _listView.SelectedObjects;
            var inverted = FilteredUninstallers.Except(selected);
            ChangeSelection(inverted);
        }

        private InventorySnapshot ListRefreshThread(LoadingDialogInterface dialogInterface)
        {
            dialogInterface.SetSubProgressVisible(true);
            var progressMax = 0;
            var options = DesktopDiscoverySettings.Capture(_settings.Settings, Program.AppInfoCache.Capture(), _notes,
                PremadeDialogs.GenericError);
            void ReportProgress(ListGenerationProgress x)
            {
                progressMax = x.TotalCount + 1;
                dialogInterface.SetMaximum(progressMax);
                dialogInterface.SetProgress(x.CurrentCount, x.Message);

                var inner = x.Inner;
                if (inner != null)
                {
                    dialogInterface.SetSubMaximum(inner.TotalCount);
                    dialogInterface.SetSubProgress(inner.CurrentCount, inner.Message);
                }
                else
                {
                    dialogInterface.SetSubMaximum(-1);
                    dialogInterface.SetSubProgress(0, string.Empty);
                }

                if (dialogInterface.Abort)
                    throw new OperationCanceledException();
            }

            var snapshot = InventorySnapshot.Discover(options, Program.AssemblyLocation.FullName, reportError =>
            {
                var entries = ApplicationUninstallerFactory.GetUninstallerEntries(ReportProgress, options, reportError, dialogInterface.CancellationToken);
                if (!string.IsNullOrEmpty(Program.InstalledRegistryKeyName))
                    entries.RemoveAll(x => PathTools.PathsEqual(x.RegistryKeyName, Program.InstalledRegistryKeyName));
                return entries;
            });
            if (dialogInterface.Abort) throw new OperationCanceledException();
            dialogInterface.SetProgress(progressMax, Localisable.Progress_Finishing, true);
            dialogInterface.SetSubMaximum(2);
            dialogInterface.SetSubProgress(0, string.Empty);

            dialogInterface.SetSubProgress(1, Localisable.Progress_Finishing_Icons);
            try
            {
                _iconGetter.UpdateIconList(snapshot.Entries);
            }
            catch (Exception ex)
            {
                PremadeDialogs.GenericError(ex);
            }

            dialogInterface.SetSubProgressVisible(false);


            _reference.SafeInvoke(() =>
            {
                if (_reference.WindowState == FormWindowState.Minimized)
                    _reference.WindowState = FormWindowState.Normal;
            });
            if (dialogInterface.Abort) throw new OperationCanceledException();
            return snapshot;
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

            _listView.ListView.UpdateColumnFiltering();

        }

        public void SelectAllItems(object sender, EventArgs e)
        {
            var selected = _listView.ListView.CheckBoxes ? _listView.CheckedObjects : _listView.SelectedObjects;
            var added = selected.Union(FilteredUninstallers);
            ChangeSelection(added);
        }






        public bool SelectItemFromKeystroke(Keys keyCode)
        {
            var keyName = keyCode.ToLetterOrNumberString();

            if (keyName != null)
            {
                var selectedObj =
                    FilteredUninstallers.FirstOrDefault(
                        x => x.DisplayName.StartsWith(keyName, StringComparison.InvariantCultureIgnoreCase));

                _listView.ListView.DeselectAll();

                if (selectedObj != null)
                {
                    _listView.ListView.SelectObject(selectedObj, true);
                    _listView.ListView.EnsureModelVisible(selectedObj);

                    return true;
                }
            }
            return false;
        }

        public sealed class ListRefreshEventArgs : EventArgs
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
