/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Media;
using System.Threading;
using System.Windows.Forms;
using BulkCrapUninstaller.Functions;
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
        private readonly Action<IReadOnlyCollection<BulkUninstallEntry>> _uninstallManuallyAction;
        private readonly SleepControls _sleep = new();
        private int _refreshQueued;
        private int _sleepTimePassed;

        public static void ShowUninstallDialog(BulkUninstallTask status,
            Action<IReadOnlyCollection<BulkUninstallEntry>> uninstallManuallyAction)
        {
            using var window = new UninstallProgressWindow(status, uninstallManuallyAction);
            window.ShowDialog(MessageBoxes.DefaultOwner);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);

            progressBar1.Maximum = _currentTargetStatus.AllUninstallersList.Count;
            _currentTargetStatus.OnStatusChanged += currentTargetStatus_OnCurrentTaskChanged;
            _settings.Subscribe((_, _) => UpdatePowerRequest(), settings => settings.UninstallPreventShutdown, this);
            UpdatePowerRequest();
            currentTargetStatus_OnCurrentTaskChanged(this, EventArgs.Empty);

            var workingArea = Screen.FromControl(this).WorkingArea;
            Location = new Point(workingArea.Right - Size.Width - 5, workingArea.Top + 10);

            Refresh();
            Opacity = 1;
        }

        private UninstallProgressWindow(BulkUninstallTask status,
            Action<IReadOnlyCollection<BulkUninstallEntry>> uninstallManuallyAction)
        {
            _currentTargetStatus = status;
            _uninstallManuallyAction = uninstallManuallyAction;
            InitializeComponent();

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
            olvColumnStatus.Value = entry => entry.CurrentError is { } error
                ? string.Concat(entry.CurrentStatus.GetLocalisedName(), " - ", error.Message)
                : entry.CurrentStatus.GetLocalisedName();
            olvColumnIsSilent.Value = entry => entry.IsSilentPossible.ToYesNo();
            olvColumnId.Value = entry => entry.Id;

            olvColumnStatus.GroupBy = rowObject => rowObject.CurrentStatus;
            olvColumnName.GroupBy = rowObject => BulkCrapUninstaller.Functions.ApplicationList.ListViewDelegates.GetFirstCharGroupKeyGetter(rowObject.UninstallerEntry);
            olvColumnId.GroupBy = rowObject => rowObject.Id / 10;

            objectListView1.Rows.Primary = olvColumnStatus;
            objectListView1.Rows.Secondary = olvColumnId;

            forceUpdateTimer.Tick += (o, args) =>
            {
                if (!_currentTargetStatus.Finished)
                    currentTargetStatus_OnCurrentTaskChanged(o, args);
                else
                    forceUpdateTimer.Stop();
            };

            checkBoxFinishSleep.Enabled = !status.Configuration.Simulate;
            checkBoxFinishSleep.CheckedChanged += (_, _) => UpdateSleepCountdown();
            sleepTimer.Interval = 1000;
            sleepTimer.Tick += (_, _) =>
            {
                if (!CanSleepAfterBatch())
                {
                    UpdateSleepCountdown();
                    return;
                }

                const int delay = 30;
                _sleepTimePassed++;
                if (_sleepTimePassed < delay)
                {
                    label1.Text = Localisable.UninstallProgressWindow_TaskDone + Environment.NewLine +
                                  string.Format(CultureInfo.CurrentCulture,
                                      Localisable.UninstallProgressWindow_StatusPuttingToSleepInSeconds, delay - _sleepTimePassed);
                    return;
                }

                checkBoxFinishSleep.Checked = false;
                if (!SleepControls.PutToSleep()) SystemSounds.Beep.Play();
            };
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
            task.Finished && !task.Aborted && !task.Configuration.Simulate &&
            task.AllUninstallersList.All(entry => entry.CurrentStatus == UninstallStatus.Completed && !entry.IsRunning);

        private bool CanSleepAfterBatch() => checkBoxFinishSleep.Checked && BatchSucceeded(_currentTargetStatus);

        private void UpdateSleepCountdown()
        {
            sleepTimer.Enabled = CanSleepAfterBatch();
            _sleepTimePassed = 0;
            if (_currentTargetStatus.Finished && !sleepTimer.Enabled)
                label1.Text = Localisable.UninstallProgressWindow_TaskDoneNextStep;
        }

        private IEnumerable<BulkUninstallEntry> SelectedTaskEntries
            => objectListView1.SelectedObjects;

        private IEnumerable<ApplicationUninstallerEntry> SelectedUninstallerEntries
            => SelectedTaskEntries.Select(x => x.UninstallerEntry);

        private void buttonClose_Click(object sender, EventArgs e)
        {
            Close();
        }

        private void currentTargetStatus_OnCurrentTaskChanged(object sender, EventArgs e)
        {
            // Status can be raised on several worker threads. Publish one batch per UI turn.
            if (!IsHandleCreated || IsDisposed || Disposing || Interlocked.Exchange(ref _refreshQueued, 1) != 0) return;
            try
            {
                BeginInvoke(() =>
                {
                    Interlocked.Exchange(ref _refreshQueued, 0);
                    if (IsDisposed || Disposing) return;
                    UpdatePowerRequest();
                    forceUpdateTimer.Stop();
                    objectListView1.SetObjects(_currentTargetStatus.AllUninstallersList, true);
                    if (_currentTargetStatus.Finished) OnTaskFinished();
                    else
                    {
                        OnTaskUpdated();
                        forceUpdateTimer.Start();
                    }
                });
            }
            catch (InvalidOperationException) when (!IsHandleCreated || IsDisposed || Disposing)
            {
                Interlocked.Exchange(ref _refreshQueued, 0);
            }
        }

        private void OnTaskFinished()
        {
            if (!_currentTargetStatus.Aborted && _currentTargetStatus.Configuration.PreferQuiet)
            {
                var failedSilent = _currentTargetStatus.AllUninstallersList
                    .Where(x => x.CurrentStatus == UninstallStatus.Failed && x.IsSilentPossible &&
                                x.UninstallerEntry.UninstallerKind is not (UninstallerType.Steam or UninstallerType.Oculus))
                    .ToList();
                if (failedSilent.Count > 0 && MessageBoxes.AskToRetryFailedQuietAsLoud(this, failedSilent.Select(x => x.UninstallerEntry.DisplayName)))
                {
                    if (QueueInteractive(failedSilent))
                    {
                        objectListView1.Rebuild();
                        _currentTargetStatus.Start();
                        return;
                    }
                }
            }

            label1.Text = Localisable.UninstallProgressWindow_TaskDoneNextStep;
            checkBoxFinishSleep.Enabled = BatchSucceeded(_currentTargetStatus);
            if (!checkBoxFinishSleep.Enabled) checkBoxFinishSleep.Checked = false;
            UpdateSleepCountdown();
            progressBar1.Value = progressBar1.Maximum;
            buttonClose.Text = Buttons.ButtonClose;
            pictureBox1.Image = Resources.check;
            buttonClose.Enabled = true;

            WindowsTools.FlashTaskbar(this);
            SystemSounds.Exclamation.Play();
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
                var statusString = string.Join("; ",
                    uninstList.Where(x1 => x1.CurrentStatus == UninstallStatus.Uninstalling)
                        .Select(x2 => x2.UninstallerEntry.DisplayName));

                label1.Text = string.Format(CultureInfo.CurrentCulture, "{0} {1}/{2}: {3}",
                    Localisable.UninstallProgressWindow_Uninstalling, progress, uninstList.Count, statusString);

                buttonClose.Text = Buttons.ButtonCancel;
                progressBar1.Value = progress;
                progressBar1.Style = ProgressBarStyle.Continuous;
            }
            finally
            {
                ResumeLayout();
            }
        }

        private void UninstallProgressWindow_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.WindowsShutDown)
            {
                e.Cancel = DelayShutdown;
                return;
            }

            if (_currentTargetStatus.Finished || _currentTargetStatus.Aborted ||
                e.CloseReason != CloseReason.UserClosing) return;

            if (MessageBoxes.TaskStopConfirmation(this) == MessageBoxes.PressedButton.Yes)
            {
                _currentTargetStatus.Aborted = true;
                UpdatePowerRequest();
                buttonClose.Enabled = false;
            }

            e.Cancel = true;
        }

        private void toolStripButtonSettings_Click(object sender, EventArgs e)
        {
            using (var sw = new SettingsWindow())
            {
                sw.OpenedTab = 1;
                sw.ShowDialog();
            }

            _currentTargetStatus.OneLoudLimit = _settings.Settings.UninstallConcurrentOneLoud;
            _currentTargetStatus.ConcurrentUninstallerCount = _settings.Settings.UninstallConcurrency
                ? _settings.Settings.UninstallConcurrentMaxCount
                : 1;
        }

        private void toolStripButtonProperties_Click(object sender, EventArgs e)
        {
            using (var propertiesWindow = new PropertiesWindow())
            {
                propertiesWindow.ShowPropertiesDialog(this, SelectedUninstallerEntries);
            }
        }

        private void toolStripButtonFolderOpen_Click(object sender, EventArgs e)
        {
            var sourceDirs = SelectedUninstallerEntries.Where(x => x.InstallLocation.IsNotEmpty())
                .Select(y => y.InstallLocation).ToList();

            if (MessageBoxes.OpenDirectoriesMessageBox(sourceDirs.Count))
            {
                try
                {
                    sourceDirs.ForEach(x => Process.Start(new ProcessStartInfo(x) { UseShellExecute = true }));
                }
                catch (Exception ex)
                {
                    MessageBoxes.OpenDirectoryError(ex);
                }
            }
        }

        private bool QueueInteractive(IEnumerable<BulkUninstallEntry> entries)
        {
            if (_currentTargetStatus.Aborted) return false;
            var queued = false;
            foreach (var entry in entries)
                queued |= entry.TryQueueInteractive();
            return queued;
        }

        private void toolStripButtonRun_Click(object sender, EventArgs e)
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

        private void objectListView1_SelectedIndexChanged(object sender, EventArgs e)
        {
            var ste = SelectedTaskEntries.ToList();

            toolStripButtonFolderOpen.Enabled = ste.Any(x => x.UninstallerEntry.InstallLocation.IsNotEmpty());
            toolStripButtonProperties.Enabled = ste.Any();

            toolStripButtonRun.Enabled = !_currentTargetStatus.Aborted && ste.Any(x => x.CanRunInteractively);

            toolStripButtonSkip.Enabled = ste.Any(x =>
                x.CurrentStatus != UninstallStatus.Skipped && x.CurrentStatus != UninstallStatus.Completed &&
                x.CurrentStatus != UninstallStatus.Invalid && x.CurrentStatus != UninstallStatus.Protected && x.CurrentStatus != UninstallStatus.Unconfirmed &&
                !(x.CurrentStatus == UninstallStatus.Uninstalling &&
                  x.UninstallerEntry.UninstallerKind == UninstallerType.Msiexec));

            toolStripButtonTerminate.Enabled = ste.Any(x => x.CurrentStatus == UninstallStatus.Uninstalling);
        }

        private void toolStripButtonTerminate_Click(object sender, EventArgs e)
        {
            SelectedTaskEntries.ForEach(x => x.SkipWaiting(true));
        }

        private void toolStripButtonSkip_Click(object sender, EventArgs e)
        {
            SelectedTaskEntries.ForEach(x => x.SkipWaiting(false));
        }

        private void toolStripButtonHelp_Click(object sender, EventArgs e)
        {
            MessageBoxes.DisplayHelp();
        }

        private void toolStripButtonManualUninstall_Click(object sender, EventArgs e)
        {
            var targetGroups = SelectedTaskEntries.GroupBy(x => x.IsRunning).ToList();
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
            OnTaskUpdated();
        }

        private void contextMenuStrip1_Opening(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (objectListView1.SelectedObjects.Count == 0)
                e.Cancel = true;
        }
    }
}