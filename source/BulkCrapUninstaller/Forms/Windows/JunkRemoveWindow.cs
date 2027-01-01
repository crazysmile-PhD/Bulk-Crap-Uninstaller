using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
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

        private readonly List<IJunkResult> _candidates;
        private readonly bool _automaticRegistryBackup;
        private readonly HashSet<IJunkResult> _recommended;
        private bool _confirmLowConfidenceMessageShown;
        private Font? _headingFont;

        internal JunkRemoveWindow(IEnumerable<IJunkResult> junk, bool scanComplete, bool targeted = false,
            bool automaticRegistryBackup = false, bool showLowConfidence = true)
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
                if (targeted) headerConfTitle.Text = Text;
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

            _candidates = junk.ToList();
            _recommended = CleanupSelection.Recommended(_candidates);
            _automaticRegistryBackup = automaticRegistryBackup;
            if (!targeted) checkBoxHideLowConfidence.Checked = !showLowConfidence;

            AcceptButton = buttonCancel;
            if (targeted) ConfigureTargetedReview();
            ActiveControl = buttonCancel;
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
                MessageBox.Show(this, Localisable.CleanupSelectionConflict + Environment.NewLine + Environment.NewLine +
                    "☑ " + conflict.Parent.GetDisplayName() + Environment.NewLine +
                    "☐ " + conflict.Unchecked.GetDisplayName(), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            Enabled = false;
            try
            {
                if (selected.Any(x => x is not FileSystemJunk && !(_automaticRegistryBackup && x is RegistryKeyJunk)))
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
            var dir = Path.Combine(backupPath, GetUniqueBackupName(DateTime.Now));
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
                .Where(part => part.Change != 0 || part.Reason.IsNotEmpty())
                .ToLookup(part => part.Change > 0, part => $"{part.Change:+0;-0;0}  {part.Reason}".TrimEnd());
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
                    using var writer = new StreamWriter(stream, leaveOpen: true);
                    foreach (var item in objectListViewMain.FilteredObjects) writer.WriteLine(item.ToLongString());
                });
            }
            catch (Exception ex) when (AppUninstaller.IsOperationFailure(ex))
            {
                e.Cancel = true;
                MessageBoxes.ExportFailed(ex.Message, this);
            }
        }

        internal static string GetUniqueBackupName(DateTime time)
        {
            return "BCU Backup " + time.ToString(BackupDateFormat, CultureInfo.InvariantCulture)
                + " " + Guid.NewGuid().ToString("N");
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
            SuspendLayout();
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = objectListViewMain.Font;
            BackColor = SystemColors.Window;
            MinimumSize = new Size(650, 360);
            ClientSize = new Size(972, 240 + Math.Clamp(_candidates.Count, 4, 10) * 40);
            Padding = new Padding(16);
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;

            groupBox1.Visible = panel1.Visible = false;
            _headingFont = new Font(Font.FontFamily, 15f, FontStyle.Bold);
            headerConfTitle.Font = _headingFont;
            headerConfTitle.Padding = new Padding(0, 0, 0, 8);
            headerIntro.Text = labels.GetString("DirectCleanupIntro", CultureInfo.CurrentUICulture);
            if (_automaticRegistryBackup && _candidates.Any(item => item is RegistryKeyJunk))
                headerIntro.Text += Environment.NewLine + labels.GetString("RegistryReviewIntro", CultureInfo.CurrentUICulture);
            headerIntro.Padding = new Padding(0, 0, 0, 12);
            foreach (var label in new[] { headerConfTitle, headerIntro })
            {
                label.AutoSize = true;
                label.MaximumSize = Size.Empty;
                label.Dock = DockStyle.Fill;
                label.UseMnemonic = false;
            }

            var recommended = labels.GetString("RecommendedItem", CultureInfo.CurrentUICulture);
            var optional = labels.GetString("OptionalItem", CultureInfo.CurrentUICulture);
            olvColumnSafety.Value = item =>
                $"{(_recommended.Contains(item) ? recommended : optional)}  ({item.Confidence.RawConfidence:+0;-0;0})";
            olvColumnSafety.Width = LogicalToDeviceUnits(154);
            olvColumnUninstallerName.Width = LogicalToDeviceUnits(184);
            olvColumnPath.MinimumWidth = LogicalToDeviceUnits(210);
            olvColumnPath.FillsFreeSpace = true;
            objectListViewMain.AccessibleName = Text;
            objectListViewMain.CheckOnRowClick = false;
            objectListViewMain.GridLines = false;
            olvColumnSafety.Text = labels.GetString("DirectCleanupType", CultureInfo.CurrentUICulture);
            olvColumnUninstallerName.Text = UninstallTools.Properties.Localisation.DisplayName;
            objectListViewMain.RebuildColumns();

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 4 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            foreach (var control in new Control[] { headerConfTitle, headerIntro, objectListViewMain })
            {
                layout.Controls.Add(control);
                layout.SetColumnSpan(control, 3);
            }
            var column = 0;
            foreach (var button in new[] { buttonExport, buttonAccept, buttonCancel })
            {
                button.AutoSize = true;
                button.MinimumSize = new Size(112, 42);
                button.Padding = new Padding(10, 3, 10, 3);
                button.Margin = new Padding(3, 12, 3, 0);
                button.Anchor = AnchorStyles.Left;
                layout.Controls.Add(button, column++, 3);
            }
            DialogLayout.Primary(buttonAccept);
            Controls.Add(layout);
            ResumeLayout(true);
        }

        private void SetupListView(IEnumerable<IJunkResult> junk, bool targeted)
        {
            if (!targeted) olvColumnSafety.Value = static item => item.Confidence.Level.GetLocalisedName();
            olvColumnPath.GroupBy = static item => item.Source?.CategoryName ?? CommonStrings.Unknown;
            olvColumnPath.Value = static item => item.GetDisplayName();
            olvColumnUninstallerName.Value = static item =>
                !string.IsNullOrEmpty(item.Application?.DisplayName) ? item.Application.DisplayName :
                item.Source?.CategoryName ?? Localisable.NotAvailable;
            if (!targeted) objectListViewMain.Rows.Filter = JunkListFilter;
            objectListViewMain.Rows.Primary = olvColumnUninstallerName;
            objectListViewMain.Rows.Direction = SortOrder.Ascending;
            objectListViewMain.SetObjects(junk);
            objectListViewMain.SetChecks(objectListViewMain.FilteredObjects.Where(_recommended.Contains));
        }
    }
}
