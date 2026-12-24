/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using ModelList;
using BulkCrapUninstaller.Functions;
using BulkCrapUninstaller.Functions.Tools;
using BulkCrapUninstaller.Properties;
using Klocman;
using Klocman.Extensions;
using Klocman.Forms.Tools;
using Klocman.Resources;
using Klocman.Tools;
using UninstallTools.Junk;
using UninstallTools.Junk.Confidence;
using UninstallTools.Junk.Containers;

namespace BulkCrapUninstaller.Forms
{
    internal partial class JunkRemoveWindow : Form
    {
        private static readonly string SelectionBoxText = Localisable.JunkRemove_SelectionBoxText;

        private static readonly string BackupDateFormat =
            new CultureInfo("en-US", false).DateTimeFormat.SortableDateTimePattern.Replace(':', '-').Replace('T', '_');

        private readonly IReadOnlyList<IJunkResult> _candidates;
        private bool _confirmLowConfidenceMessageShown;

        internal JunkRemoveWindow(IEnumerable<IJunkResult> junk, bool scanComplete, bool targeted = false)
        {
            InitializeComponent();
            var title = Text;
            var updatePending = false;
            void UpdateSelection()
            {
                updatePending = false;
                if (IsDisposed || Disposing) return;
                var count = SelectedJunk.Count();
                buttonAccept.Enabled = scanComplete && count > 0;
                Text = $"{title} ({count}/{objectListViewMain.Items.Count})";
            }

#nullable enable annotations
            void QueueSelectionUpdate(object? sender, EventArgs args)
#nullable restore annotations
            {
                if (updatePending || !IsHandleCreated || Disposing || IsDisposed) return;
                updatePending = true;
                BeginInvoke((Action)UpdateSelection);
            }

            Icon = Resources.Icon_Logo;

            _candidates = targeted ? junk.Where(item => item.Confidence.HasDirectEvidence).ToList() : junk.ToList();

            AcceptButton = buttonCancel;
            ActiveControl = buttonCancel;
            if (targeted) ConfigureTargetedReview();
            SetupListView(_candidates, targeted);

            if (!targeted && _candidates.All(x => x.Confidence.RawConfidence < 0))
            {
                _confirmLowConfidenceMessageShown = true;
                checkBoxHideLowConfidence.Checked = false;
                checkBoxHideLowConfidence.Enabled = false;
            }
            else if (!targeted && _candidates.All(x => x.Confidence.RawConfidence >= 0))
                checkBoxHideLowConfidence.Enabled = false;

            if (!targeted)
            {
                new[] { ConfidenceLevel.VeryGood, ConfidenceLevel.Good, ConfidenceLevel.Questionable, ConfidenceLevel.Bad }
                    .ForEach(x => comboBoxChecker.Items.Add(new Choice<ConfidenceLevel>(x, static value => value.GetLocalisedName())));
                comboBoxChecker_DropDownClosed(this, EventArgs.Empty);
            }
            objectListViewMain.ChecksChanged += QueueSelectionUpdate;
            checkBoxHideLowConfidence.CheckedChanged += QueueSelectionUpdate;
            Shown += QueueSelectionUpdate;
            UpdateSelection();
        }

        public IEnumerable<IJunkResult> SelectedJunk => objectListViewMain.CheckedObjects;

        private void buttonAccept_Click(object sender, EventArgs e)
        {
            if (!buttonAccept.Enabled) return;
            var selected = SelectedJunk.ToList();
            if (selected.Count == 0) return;
            if (CleanupSelection.FindConflict(_candidates, selected) is { } conflict)
            {
                MessageBox.Show(this, Localisable.ResourceManager.GetString("CleanupSelectionConflict",
                    CultureInfo.CurrentUICulture) + Environment.NewLine + Environment.NewLine +
                    "☑ " + conflict.Parent.GetDisplayName() + Environment.NewLine +
                    "☐ " + conflict.Unchecked.GetDisplayName(), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            Enabled = false;
            try
            {
                if (selected.Any(x => x is not FileSystemJunk))
                {
                    if (Settings.Default.BackupLeftovers == YesNoAsk.Ask)
                    {
                        switch (MessageBoxes.BackupRegistryQuestion(this))
                        {
                            case MessageBoxes.PressedButton.Yes:
                                var path = MessageBoxes.SelectFolder(
                                    Localisable.JunkRemoveWindow_SelectBackupDirectoryTitle);

                                if (string.IsNullOrEmpty(path))
                                    return;

                                try
                                {
                                    CreateBackup(path);
                                    Settings.Default.BackupLeftoversDirectory = path;
                                }
                                catch (OperationCanceledException)
                                {
                                    goto case MessageBoxes.PressedButton.Yes;
                                }

                                break;

                            case MessageBoxes.PressedButton.No:
                                break;

                            default:
                                return;
                        }
                    }
                    else if (Settings.Default.BackupLeftovers == YesNoAsk.Yes)
                    {
                        while (true)
                        {
                            if (Directory.Exists(Settings.Default.BackupLeftoversDirectory))
                            {
                                try
                                {
                                    CreateBackup(Settings.Default.BackupLeftoversDirectory);
                                    break;
                                }
                                catch (OperationCanceledException)
                                {
                                }
                            }

                            Settings.Default.BackupLeftoversDirectory =
                                MessageBoxes.SelectFolder(Localisable.JunkRemoveWindow_SelectBackupDirectoryTitle);

                            if (string.IsNullOrEmpty(Settings.Default.BackupLeftoversDirectory))
                            {
                                Settings.Default.BackupLeftoversDirectory = string.Empty;
                                Settings.Default.BackupLeftovers = YesNoAsk.Ask;
                                return;
                            }
                        }
                    }
                }

                DialogResult = DialogResult.OK;
                Close();
            }
            finally
            {
                Enabled = true;
            }
        }

        private void CreateBackup(string backupPath)
        {
            var dir = Path.Combine(backupPath, GetUniqueBackupName());
            if (string.IsNullOrEmpty(backupPath) || !Directory.Exists(backupPath))
            {
                PremadeDialogs.GenericError($"The parent directory does not exist:\n{backupPath}\n\nPlease choose a different backup location.");
                throw new OperationCanceledException();
            }
            try
            {
                Directory.CreateDirectory(dir);
            }
            catch (Exception ex) when (ExternalFailure.Path(ex))
            {
                PremadeDialogs.GenericError(ex);
                throw new OperationCanceledException(ex.Message, ex);
            }

            RunBackup(dir);
        }

        private void buttonExport_Click(object sender, EventArgs e)
        {
            exportDialog.ShowDialog();
        }

        private void checkBoxHideLowConfidence_CheckedChanged(object sender, EventArgs e)
        {
            objectListViewMain.Rebuild();
        }

        private void checkBoxHideLowConfidence_Click(object sender, EventArgs e)
        {
            if (!checkBoxHideLowConfidence.Checked)
            {
                if (_confirmLowConfidenceMessageShown || MessageBoxes.ConfirmLowConfidenceQuestion(this))
                    _confirmLowConfidenceMessageShown = true;
                else
                    checkBoxHideLowConfidence.Checked = true;
            }
        }

        private void comboBoxChecker_DropDown(object sender, EventArgs e)
        {
            comboBoxChecker.Items.Remove(SelectionBoxText);

        }

        private void comboBoxChecker_DropDownClosed(object sender, EventArgs e)
        {
            if (comboBoxChecker.SelectedItem is Choice<ConfidenceLevel> choice)
            {
                var selectedConfidence = choice.Value;

                if ((selectedConfidence != ConfidenceLevel.Bad && selectedConfidence != ConfidenceLevel.Questionable)
                    || MessageBoxes.ConfirmLowConfidenceQuestion(this))
                {
                    SelectUpTo(selectedConfidence);
                }
            }

            comboBoxChecker.Items.Add(SelectionBoxText);
            comboBoxChecker.SelectedItem = SelectionBoxText;

        }

        private void comboBoxChecker_SelectedIndexChanged(object sender, EventArgs e)
        {
            objectListViewMain.Rebuild();
        }

        private void copyToClipboardToolStripMenuItem_Click(object sender, EventArgs e)
        {
            ImportExport.CopyToClipboard(objectListViewMain.SelectedObjects.Select(x => x.ToLongString()));
        }

        private void detailsToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (objectListViewMain.SelectedObjects is not [var item, ..]) return;
            DisplayDetails(item);
        }

        private static void DisplayDetails(IJunkResult item)
        {
            var reasons = item.Confidence.ConfidenceParts
                .Where(part => part.Reason.IsNotEmpty())
                .ToLookup(part => part.Change > 0, part => part.Reason);
            var positives = string.Join(Environment.NewLine, reasons[true].DefaultIfEmpty(Localisable.Empty));
            var negatives = string.Join(Environment.NewLine, reasons[false].DefaultIfEmpty(Localisable.Empty));

            MessageBox.Show(UiText.Format(Localisable.JunkRemove_Details_Message,
                item.Confidence.RawConfidence, positives, negatives), Localisable.JunkRemove_Details_Title,
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void exportDialog_FileOk(object sender, CancelEventArgs e)
        {
            try
            {
                LocalFile.Replace(exportDialog.FileName, stream =>
                {
                    using var writer = new StreamWriter(stream);
                    foreach (var item in objectListViewMain.FilteredObjects) writer.WriteLine(item.ToLongString());
                });
            }
            catch (Exception ex) when (AppUninstaller.IsOperationFailure(ex))
            {
                e.Cancel = true;
                MessageBoxes.ExportFailed(ex.Message, this);
            }
        }

        private static string GetUniqueBackupName()
        {
            return "BCU Backup " + DateTime.Now.ToString(BackupDateFormat, CultureInfo.InvariantCulture);
        }

        private bool JunkListFilter(IJunkResult item) =>
            !checkBoxHideLowConfidence.Checked || item.Confidence.RawConfidence >= 0;

        private void objectListViewMain_CellDoubleClick(object sender, CellEventArgs<IJunkResult> e)
        {
            objectListViewMain.SelectObjects([e.Model]);
            OpenJunkNodePreview(e.Model);
        }

        private void objectListViewMain_CellRightClick(object sender, CellEventArgs<IJunkResult> e)
        {
            objectListViewMain.SelectObjects([e.Model]);
            listViewContextMenuStrip.Show(objectListViewMain, e.Location);
        }

        private static void OpenJunkNodePreview(IJunkResult item)
        {
            try
            {
                item.Open();
            }
            catch (Exception ex) when (AppUninstaller.IsOperationFailure(ex))
            {
                PremadeDialogs.GenericError(ex);
            }
        }

        private void openToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (objectListViewMain.SelectedObjects is not [var item, ..]) return;
            OpenJunkNodePreview(item);
        }

        private void RunBackup(string targetdir)
        {
            var failed = new List<string>();
            foreach (var junkNode in SelectedJunk)
            {
                try
                {
                    junkNode.Backup(targetdir);
                }
                catch (Exception ex) when (AppUninstaller.IsOperationFailure(ex))
                {
                    var displayName = junkNode.GetDisplayName();
                    failed.Add(ex.Message + " - " + displayName);
                    Console.WriteLine($"Backup failed for item {displayName} with exception: {ex}");
                }
            }

            if (failed.Count > 0)
            {
                failed.Sort();

                if (failed.Count > 6)
                {
                    failed.RemoveRange(5, failed.Count - 5);
                    failed.Add("…");
                }

                if (MessageBoxes.BackupFailedQuestion(string.Join("\n", failed), this)
                    != MessageBoxes.PressedButton.Yes)
                {
                    throw new OperationCanceledException();
                }
            }
        }

        private void SelectUpTo(ConfidenceLevel selectedConfidenceLevel)
        {
            objectListViewMain.SelectObjects([]);
            objectListViewMain.SetChecks(objectListViewMain.FilteredObjects
                .Where(x => x.Confidence.Level >= selectedConfidenceLevel));
        }

        private void ConfigureTargetedReview()
        {
            var labels = new ComponentResourceManager(typeof(JunkRemoveWindow));
            comboBoxChecker.Visible = checkBoxHideLowConfidence.Visible = false;
            headerConfTitle.Visible = headerConfInfo.Visible = false;
            detailsToolStripMenuItem.Visible = false;
            headerIntro.Text = labels.GetString("DirectCleanupIntro", CultureInfo.CurrentUICulture);
            olvColumnSafety.Text = labels.GetString("DirectCleanupType", CultureInfo.CurrentUICulture);
            olvColumnSafety.Width = LogicalToDeviceUnits(165);
            olvColumnUninstallerName.Width = LogicalToDeviceUnits(186);
            olvColumnPath.MinimumWidth = LogicalToDeviceUnits(210);
            olvColumnPath.FillsFreeSpace = true;
            objectListViewMain.CheckOnRowClick = true;
            objectListViewMain.RebuildColumns();

            var actions = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false
            };
            panel1.Controls.Add(actions);
            panel1.Height = LogicalToDeviceUnits(56);
            foreach (var button in new[] { buttonCancel, buttonAccept, buttonExport })
            {
                button.AutoSize = true;
                button.MinimumSize = LogicalToDeviceUnits(new System.Drawing.Size(112, 40));
                button.Margin = new Padding(LogicalToDeviceUnits(5));
                button.Anchor = AnchorStyles.Top;
                actions.Controls.Add(button);
            }
        }

        private void SetupListView(IEnumerable<IJunkResult> junk, bool targeted)
        {
            olvColumnSafety.Value = targeted
                ? static item => item.Source?.CategoryName ?? CommonStrings.Unknown
                : static item => item.Confidence.Level.GetLocalisedName();
            olvColumnPath.GroupBy = static item => item.Source?.CategoryName ?? CommonStrings.Unknown;
            olvColumnPath.Value = static item => item.GetDisplayName();
            olvColumnUninstallerName.Value = static item =>
                !string.IsNullOrEmpty(item.Application?.DisplayName) ? item.Application.DisplayName :
                item.Source?.CategoryName ?? Localisable.NotAvailable;
            if (!targeted) objectListViewMain.Rows.Filter = JunkListFilter;
            objectListViewMain.Rows.Primary = olvColumnUninstallerName;
            objectListViewMain.Rows.Direction = SortOrder.Ascending;
            objectListViewMain.SetObjects(junk);
            if (targeted)
                objectListViewMain.SetChecks(objectListViewMain.FilteredObjects);
            else
                SelectUpTo(ConfidenceLevel.Good);
        }
    }
}
