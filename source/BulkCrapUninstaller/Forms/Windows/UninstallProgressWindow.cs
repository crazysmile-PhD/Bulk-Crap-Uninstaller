#nullable enable
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Media;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using BulkCrapUninstaller.Functions;
using BulkCrapUninstaller.Functions.Tools;
using BulkCrapUninstaller.Properties;
using Klocman.Binding.Settings;
using Klocman.Extensions;
using Klocman.Forms;
using Klocman.Forms.Tools;
using Klocman.Tools;
using UninstallTools;
using UninstallTools.Uninstaller;

namespace BulkCrapUninstaller.Forms
{
    internal sealed partial class UninstallProgressWindow : Form
    {
        private readonly SettingBinder<Settings> _settings = Settings.Default.SettingBinder;

        private readonly BulkUninstallTask _currentTargetStatus;
        private readonly ExitGuard _exitGuard;
        private readonly ProgressActions _actions;
        private readonly Action<IReadOnlyCollection<BulkUninstallEntry>> _uninstallManuallyAction;
        private readonly Func<ApplicationUninstallerEntry[], bool> _checkBeforeRetry;
        private readonly SleepControls _sleep = new();
        private int _refreshQueued;
        private long _handledRun = -1;
        private long _countdownStarted;
        private bool _reviewing;
        private readonly CompositeFormat _instructions;
        private readonly CompositeFormat _sleepCountdown =
            CompositeFormat.Parse(Localisable.UninstallProgressWindow_StatusPuttingToSleepInSeconds);

        public static void ShowUninstallDialog(BulkUninstallTask status,
            Action<IReadOnlyCollection<BulkUninstallEntry>> uninstallManuallyAction,
            Func<ApplicationUninstallerEntry[], bool> checkBeforeRetry, ExitGuard exitGuard)
        {
            using var window = new UninstallProgressWindow(status, uninstallManuallyAction, checkBeforeRetry, exitGuard);
            window.ShowDialog(MessageBoxes.DefaultOwner);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);

            _currentTargetStatus.OnStatusChanged += currentTargetStatus_OnCurrentTaskChanged;
            _settings.Subscribe((_, _) => UpdatePowerRequest(), settings => settings.UninstallPreventShutdown, this);
            UpdatePowerRequest();
            currentTargetStatus_OnCurrentTaskChanged(this, EventArgs.Empty);

            var workingArea = Screen.FromControl(this).WorkingArea;
            Location = new Point(workingArea.Right - Size.Width - 5, workingArea.Top + 10);

            Refresh();
            Opacity = 1;
        }

        internal UninstallProgressWindow(BulkUninstallTask status,
            Action<IReadOnlyCollection<BulkUninstallEntry>> uninstallManuallyAction,
            Func<ApplicationUninstallerEntry[], bool> checkBeforeRetry, ExitGuard exitGuard,
            ProgressActions? actions = null)
        {
            _actions = actions ?? new ProgressActions();
            _currentTargetStatus = status;
            _uninstallManuallyAction = uninstallManuallyAction;
            _checkBeforeRetry = checkBeforeRetry;
            _exitGuard = exitGuard;
            InitializeComponent();
            _instructions = CompositeFormat.Parse(label3.Text);
            progressBar1.Maximum = status.AllUninstallersList.Count;

            Text += " - Bulk Crap Uninstaller";

            Opacity = 0;

            Icon = Resources.Icon_Logo;

            toolStrip1.Renderer = new ToolStripProfessionalRenderer(new StandardSystemColorTable());

            FormClosed += (_, _) =>
            {
                _settings.RemoveHandlers(this);
                _currentTargetStatus.OnStatusChanged -= currentTargetStatus_OnCurrentTaskChanged;
                _sleep.Release();
            };

            olvColumnName.Value = entry => entry.UninstallerEntry.DisplayName;
            olvColumnStatus.Value = entry => entry.WaitingOnLocation
                ? Localisable.UninstallWaitingOnLocation
                : entry.CurrentError is { } error
                ? string.Concat(entry.CurrentStatus.GetLocalisedName(), " - ", error.Message)
                : entry.CurrentStatus.GetLocalisedName();
            olvColumnIsSilent.Value = entry => entry.IsSilentPossible.ToYesNo();
            olvColumnId.Value = entry => entry.Id;

            olvColumnStatus.GroupBy = rowObject => rowObject.CurrentStatus;
            olvColumnName.GroupBy = rowObject => BulkCrapUninstaller.Functions.ApplicationList.ListViewDelegates.GetFirstCharGroupKeyGetter(rowObject.UninstallerEntry);
            olvColumnId.GroupBy = rowObject => rowObject.Id / 10;

            objectListView1.Rows.Primary = olvColumnStatus;
            objectListView1.Rows.Secondary = olvColumnId;

            checkBoxFinishSleep.Enabled = !status.Configuration.Simulate;
            checkBoxFinishSleep.CheckedChanged += (_, _) => UpdateSleepCountdown();
            sleepTimer.Interval = 1000;
            sleepTimer.Tick += (_, _) => TickSleep();
            objectListView1_SelectedIndexChanged(objectListView1, EventArgs.Empty);
        }

        internal void TickSleep()
        {
            if (!sleepTimer.Enabled) return;
            if (!CanSleepAfterBatch())
            {
                UpdateSleepCountdown();
                return;
            }

            const int delay = 30;
            var elapsed = _actions.Clock.GetElapsedTime(_countdownStarted);
            if (elapsed < TimeSpan.FromSeconds(delay))
            {
                label1.Text = Localisable.UninstallProgressWindow_TaskDone + Environment.NewLine +
                              string.Format(CultureInfo.CurrentCulture,
                                  _sleepCountdown, delay - (int)elapsed.TotalSeconds);
                return;
            }

            checkBoxFinishSleep.Checked = false;
            _actions.Sleep();
        }

        internal static bool ShouldDelayShutdown(BulkUninstallTask task, bool requested) =>
            requested && !task.Finished && !task.Aborted && !task.Configuration.Simulate;

        private bool DelayShutdown => ShouldDelayShutdown(_currentTargetStatus, _settings.Settings.UninstallPreventShutdown);

        private void UpdatePowerRequest()
        {
            if (DelayShutdown && IsHandleCreated) _sleep.Prevent(Handle, Localisable.UninstallProgressWindow_Uninstalling);
            else _sleep.Release();
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            _sleep.Release();
            base.OnHandleDestroyed(e);
        }

        internal static bool BatchSucceeded(BulkUninstallTask task) =>
            task.Finished && !task.Aborted && !task.QueuePaused && !task.Configuration.Simulate &&
            task.AllUninstallersList.All(entry => entry.CurrentStatus == UninstallStatus.Completed && !entry.IsRunning);

        private bool CanSleepAfterBatch() => !_reviewing && checkBoxFinishSleep.Checked && BatchSucceeded(_currentTargetStatus);

        private void UpdateSleepCountdown()
        {
            sleepTimer.Enabled = CanSleepAfterBatch();
            if (sleepTimer.Enabled) _countdownStarted = _actions.Clock.GetTimestamp();
            if (_currentTargetStatus.Finished && !sleepTimer.Enabled)
                label1.Text = Localisable.UninstallProgressWindow_TaskDoneNextStep;
        }

        private IEnumerable<BulkUninstallEntry> SelectedTaskEntries
            => objectListView1.SelectedObjects;

        private IEnumerable<ApplicationUninstallerEntry> SelectedUninstallerEntries
            => SelectedTaskEntries.Select(x => x.UninstallerEntry);

        private void buttonClose_Click(object? sender, EventArgs e)
        {
            Close();
        }

        private void currentTargetStatus_OnCurrentTaskChanged(object? sender, EventArgs e)
        {
            if (!IsHandleCreated || IsDisposed || Disposing || Interlocked.Exchange(ref _refreshQueued, 1) != 0) return;
            try
            {
                BeginInvoke(() =>
                {
                    Interlocked.Exchange(ref _refreshQueued, 0);
                    if (IsDisposed || Disposing) return;
                    UpdatePowerRequest();
                    RefreshProgress();
                });
            }
            catch (InvalidOperationException) when (!IsHandleCreated || IsDisposed || Disposing)
            {
                Interlocked.Exchange(ref _refreshQueued, 0);
            }
        }

        internal void RefreshProgress(bool afterReview = false)
        {
            if (_reviewing) return;
            objectListView1.SetObjects(_currentTargetStatus.AllUninstallersList, true);
            objectListView1_SelectedIndexChanged(objectListView1, EventArgs.Empty);
            if (_currentTargetStatus.FinishedRun is { } run)
            {
                if (_handledRun == run)
                {
                    if (afterReview) RenderFinished();
                    return;
                }
                // A retry prompt pumps messages, including already queued refreshes.
                _handledRun = run;
                OnTaskFinished(run);
            }
            else if (!_currentTargetStatus.Finished) OnTaskUpdated();
        }

        private void OnTaskFinished(long run)
        {
            if (!_currentTargetStatus.Aborted && _currentTargetStatus.Configuration.PreferQuiet)
            {
                var failedSilent = _currentTargetStatus.AllUninstallersList
                    .Where(x => x.CurrentStatus == UninstallStatus.Failed && x.IsSilentPossible && x.CanRunInteractively &&
                                x.UninstallerEntry.UninstallerKind is not (UninstallerType.Steam or UninstallerType.Oculus))
                    .ToList();
                if (failedSilent.Count > 0 && _actions.Retry(this, failedSilent.Select(x => x.UninstallerEntry.DisplayName)))
                {
                    if (!IsDisposed && _currentTargetStatus.FinishedRun == run && QueueInteractive(failedSilent))
                    {
                        objectListView1.Rebuild();
                        _currentTargetStatus.Start();
                        return;
                    }
                }
            }

            if (IsDisposed || _currentTargetStatus.FinishedRun != run) return;
            RenderFinished();
            _actions.Completed(this);
        }

        private void RenderFinished()
        {
            label1.Text = Localisable.UninstallProgressWindow_TaskDoneNextStep;
            checkBoxFinishSleep.Enabled = BatchSucceeded(_currentTargetStatus);
            if (!checkBoxFinishSleep.Enabled) checkBoxFinishSleep.Checked = false;
            UpdateSleepCountdown();
            progressBar1.Value = progressBar1.Maximum;
            buttonClose.Text = Buttons.ButtonClose;
            pictureBox1.Image = Resources.check;
            buttonClose.Enabled = true;
        }

        internal static string ActiveProcessSummary(IList<BulkUninstallEntry> entries)
        {
            var names = string.Join("; ", entries.Where(entry => entry.IsRunning)
                .Select(entry => entry.UninstallerEntry.DisplayName));
            // The status column can be too narrow to show how to leave this wait.
            return entries.Any(entry => entry.WaitingOnLocation)
                ? names + Environment.NewLine + Localisable.UninstallWaitingOnLocation
                : names;
        }

        private void OnTaskUpdated()
        {
            SuspendLayout();

            try
            {
                var uninstList = _currentTargetStatus.AllUninstallersList;

                buttonClose.Enabled = !_currentTargetStatus.Aborted;
                checkBoxFinishSleep.Enabled = !_currentTargetStatus.Configuration.Simulate && !_currentTargetStatus.Aborted;
                sleepTimer.Stop();

                var progress = uninstList.Count(x => x.CurrentStatus is not (UninstallStatus.Waiting or UninstallStatus.Uninstalling or UninstallStatus.Paused));
                label1.Text = string.Format(CultureInfo.CurrentCulture, "{0} {1}/{2}: {3}",
                    Localisable.UninstallProgressWindow_Uninstalling, progress, uninstList.Count, ActiveProcessSummary(uninstList));

                buttonClose.Text = Buttons.ButtonCancel;
                progressBar1.Value = progress;
                progressBar1.Style = ProgressBarStyle.Continuous;
            }
            finally
            {
                ResumeLayout();
            }
        }

        private void UninstallProgressWindow_FormClosing(object? sender, FormClosingEventArgs e) => HandleClosing(e);

        internal void HandleClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.WindowsShutDown)
            {
                e.Cancel = DelayShutdown;
                return;
            }

            var run = _currentTargetStatus.CurrentRun;
            if (_reviewing)
            {
                e.Cancel = true;
                return;
            }
            if (_currentTargetStatus.Finished) return;
            if (e.CloseReason is CloseReason.ApplicationExitCall or CloseReason.FormOwnerClosing)
            {
                e.Cancel = true;
                return;
            }
            if (e.CloseReason != CloseReason.UserClosing) return;

            e.Cancel = true;
            if (_currentTargetStatus.Aborted) return;
            if (_actions.ConfirmStop(this)) _currentTargetStatus.TryAbort(run);
            if (IsDisposed || Disposing) return;
            UpdatePowerRequest();
            RefreshProgress();
        }

        private void toolStripButtonSettings_Click(object? sender, EventArgs e)
        {
            SettingsWindow.ShowSettings(this, _exitGuard, 1, batchOpen: true);
            if (IsDisposed) return;

            _currentTargetStatus.OneLoudLimit = _settings.Settings.UninstallConcurrentOneLoud;
            _currentTargetStatus.ConcurrentUninstallerCount = _settings.Settings.UninstallConcurrency
                ? _settings.Settings.UninstallConcurrentMaxCount
                : 1;
            objectListView1_SelectedIndexChanged(objectListView1, EventArgs.Empty);
        }

        private void toolStripButtonProperties_Click(object? sender, EventArgs e)
        {
            using (var propertiesWindow = new PropertiesWindow())
            {
                propertiesWindow.ShowPropertiesDialog(this, SelectedUninstallerEntries);
            }
        }

        private void toolStripButtonFolderOpen_Click(object? sender, EventArgs e) =>
            InventoryFolders.Open(SelectedUninstallerEntries.Select(x => x.InstallLocation));

        private bool QueueInteractive(IEnumerable<BulkUninstallEntry> entries)
        {
            if (_currentTargetStatus.Aborted) return false;
            var ready = entries.Where(entry => entry.CanRunInteractively).ToArray();
            if (ready.Length == 0) return false;
            if (_currentTargetStatus.Finished && !_currentTargetStatus.Configuration.Simulate &&
                !_checkBeforeRetry(ready.Select(entry => entry.UninstallerEntry).ToArray())) return false;
            var queued = false;
            foreach (var entry in ready)
                queued |= entry.TryQueueInteractive();
            return queued;
        }

        private void toolStripButtonRun_Click(object? sender, EventArgs e)
        {
            var selected = SelectedTaskEntries.ToList();
            var running = selected.Where(x => x.IsRunning).ToList();
            if (running.Count != 0)
                MessageBoxes.ForceRunUninstallFailedError(this,
                    running.Select(x => x.UninstallerEntry.DisplayName).OrderBy(x => x));

            if (!QueueInteractive(selected.Except(running))) return;
            OnTaskUpdated();

            if (_currentTargetStatus.Finished)
                _currentTargetStatus.Start();
        }

        private void objectListView1_SelectedIndexChanged(object? sender, EventArgs e)
        {
            var ste = SelectedTaskEntries.ToList();

            toolStripButtonFolderOpen.Enabled = ste.Any(x => x.UninstallerEntry.InstallLocation.IsNotEmpty());
            toolStripButtonProperties.Enabled = ste.Count > 0;

            toolStripButtonRun.Enabled = runNowToolStripMenuItem.Enabled =
                !_currentTargetStatus.Aborted && ste.Any(x => x.CanRunInteractively);

            toolStripButtonManualUninstall.Enabled = manualUninstallToolStripMenuItem.Enabled =
                !_currentTargetStatus.Configuration.Simulate && !_currentTargetStatus.Aborted && ste.Any(x => !x.IsRunning);
            var skippable = ste.Count(entry => entry.CanSkip);
            toolStripButtonSkip.Enabled = skipToolStripMenuItem.Enabled = skippable > 0;
            label3.Text = string.Format(CultureInfo.CurrentCulture, _instructions,
                _currentTargetStatus.ConcurrentUninstallerCount, skippable);
        }

        private void toolStripButtonSkip_Click(object? sender, EventArgs e)
        {
            SelectedTaskEntries.ForEach(x => x.SkipWaiting());
        }

        private void toolStripButtonHelp_Click(object? sender, EventArgs e)
        {
            MessageBoxes.DisplayHelp();
        }

        private void toolStripButtonManualUninstall_Click(object? sender, EventArgs e) =>
            ReviewSelection(SelectedTaskEntries.ToArray());

        internal void ReviewSelection(IReadOnlyCollection<BulkUninstallEntry> entries)
        {
            if (_reviewing || _currentTargetStatus.Configuration.Simulate || _currentTargetStatus.Aborted) return;
            _reviewing = true;
            sleepTimer.Stop();
            try { ReviewEntries(entries); }
            finally
            {
                _reviewing = false;
                if (!IsDisposed && !Disposing) RefreshProgress(afterReview: true);
            }
        }

        private void ReviewEntries(IReadOnlyCollection<BulkUninstallEntry> entries)
        {
            var targetGroups = entries.GroupBy(x => x.IsRunning).ToList();
            var running = targetGroups.SingleOrDefault(x => x.Key);
            var notRunning = targetGroups.SingleOrDefault(x => !x.Key);

            if (running != null && running.Any())
                MessageBoxes.ForceRunUninstallFailedError(this,
                    running.Select(x => x.UninstallerEntry.DisplayName).OrderBy(x => x));

            if (notRunning == null || !notRunning.Any()) return;
            var selected = notRunning.ToList();
            var vendorEntries = selected.Where(entry => entry.UninstallerEntry.UninstallerKind is
                UninstallerType.Steam or UninstallerType.Oculus).ToList();
            if (vendorEntries.Count > 0 && !MessageBoxes.ConfirmVendorCleanup(vendorEntries))
                selected.RemoveAll(entry => vendorEntries.Contains(entry));
            if (selected.Count == 0) return;

            _uninstallManuallyAction(selected);
        }

        private void contextMenuStrip1_Opening(object? sender, System.ComponentModel.CancelEventArgs e)
        {
            if (objectListView1.SelectedObjects.Count == 0)
                e.Cancel = true;
            else
                objectListView1_SelectedIndexChanged(objectListView1, EventArgs.Empty);
        }
    }

    internal sealed class ProgressActions
    {
        internal TimeProvider Clock { get; init; } = TimeProvider.System;
        internal Action Sleep { get; init; } = () => { if (!SleepControls.PutToSleep()) SystemSounds.Beep.Play(); };
        internal Func<Form, bool> ConfirmStop { get; init; } =
            owner => MessageBoxes.TaskStopConfirmation(owner) == MessageBoxes.PressedButton.Yes;
        internal Func<Form, IEnumerable<string>, bool> Retry { get; init; } = MessageBoxes.AskToRetryFailedQuietAsLoud;
        internal Action<Form> Completed { get; init; } = window =>
        {
            WindowsTools.FlashTaskbar(window);
            SystemSounds.Exclamation.Play();
        };
    }
}