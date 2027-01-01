#nullable enable
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Windows.Forms;
using BulkCrapUninstaller.Functions;
using BulkCrapUninstaller.Properties;
using Klocman;
using Klocman.Binding.Settings;
using Klocman.Forms.Tools;

namespace BulkCrapUninstaller.Forms
{
    internal partial class SettingsWindow : Form
    {
        private readonly SettingBinder<Settings> _settings;
        private string _initialLanguage = string.Empty;
        private bool _restartRequested;

        internal static void ShowSettings(Form owner, ExitGuard exitGuard, int? tab = null, bool batchOpen = false)
        {
            using var settings = new SettingsWindow();
            if (tab is { } index) settings.OpenedTab = index;
            settings.ShowDialog(owner);
            if (settings._restartRequested)
                RequestRestart(batchOpen, exitGuard, MessageBoxes.RestartNeededForSettingChangeQuestion, () =>
                    MessageBox.Show(owner, Localisable.BatchRestartDeferred,
                        Localisable.MessageBoxes_RestartNeededForSettingChangeQuestion_Title,
                        MessageBoxButtons.OK, MessageBoxIcon.Information));
        }

        internal static void RequestRestart(bool batchOpen, ExitGuard guard, Func<bool> confirm, Action defer)
        {
            // The progress dialog also owns the transition to cleanup and post commands.
            // Changing a language must not dispose the task or skip those steps.
            if (batchOpen) defer();
            else if (confirm()) guard.Restart();
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public int OpenedTab { get { return tabControl.SelectedIndex; } set { tabControl.SelectedIndex = value; } }

        public SettingsWindow() : this(Settings.Default) { }

        internal SettingsWindow(Settings settings)
        {
            _settings = settings.SettingBinder;
            InitializeComponent();
        }

        internal static ProcessStartInfo CreateWindowsUpdateSettingsCommand() =>
            WindowsCommands.WindowsUpdate();

        private static void OpenWindowsUpdateSettings(object sender, LinkLabelLinkClickedEventArgs e)
        {
            try
            {
                using var settings = Process.Start(CreateWindowsUpdateSettingsCommand());
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or NotSupportedException)
            {
                PremadeDialogs.GenericError(ex);
            }
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);

            if (DesignMode) return;

            Icon = Resources.Icon_Logo;

            _settings.BindControl(checkBoxLoud, x => x.MessagesAskRemoveLoudItems, this);
            _settings.BindControl(checkBoxShowAllBadJunk, x => x.MessagesShowAllBadJunk, this);
            _settings.BindControl(checkBoxUpdateSearch, x => x.MiscCheckForUpdates, this);
            _settings.BindControl(checkBoxAutoLoad, x => x.MiscAutoLoadDefaultList, this);
            _settings.BindControl(checkBoxRatings, x => x.MiscUserRatings, this);
            _settings.BindControl(checkBoxColorblind, x => x.MiscColorblind, this);

            _settings.BindControl(checkBoxEnableExternal, x => x.ExternalEnable, this);
            _settings.BindControl(textBoxPreUninstall, x => x.ExternalPreCommands, this);
            _settings.BindControl(textBoxPostUninstall, x => x.ExternalPostCommands, this);

            _settings.BindControl(textBoxProgramFolders, x => x.FoldersCustomProgramDirs, this);
            _settings.BindControl(checkBoxAutoInstallFolderDetect, x => x.FoldersAutoDetect, this);
            _settings.BindControl(checkBoxRemovable, x => x.FoldersScanRemovable, this);
            _settings.Subscribe((x, y) => checkBoxRemovable.Enabled = y.NewValue, x => x.FoldersAutoDetect, this);

            _settings.BindControl(checkBoxChoco, x => x.ScanChocolatey, this);
            _settings.BindControl(checkBoxScoop, x => x.ScanScoop, this);
            _settings.BindControl(checkBoxScanSteam, x => x.ScanSteam, this);
            _settings.BindControl(checkBoxScanStoreApps, x => x.ScanStoreApps, this);
            _settings.BindControl(checkBoxOculus, x => x.ScanOculus, this);
            _settings.BindControl(checkBoxScanWinFeatures, x => x.ScanWinFeatures, this);

            _settings.BindControl(checkBoxScanDrives, x => x.ScanDrives, this);
            _settings.BindControl(checkBoxScanRegistry, x => x.ScanRegistry, this);

            SettingsChoices.AddEnumValues<YesNoAsk>(comboBoxJunk, comboBoxRestore);
            _settings.Subscribe((_, args) => SettingsChoices.SelectEnumValue(comboBoxJunk, args.NewValue),
                x => x.MessagesRemoveJunk, this);
            _settings.Subscribe((_, args) => SettingsChoices.SelectEnumValue(comboBoxRestore, args.NewValue),
                x => x.MessagesRestorePoints, this);

            SettingsChoices.AddEnumValues<UninstallerListDoubleClickAction>(comboBoxDoubleClick);
            _settings.Subscribe((_, args) => SettingsChoices.SelectEnumValue(comboBoxDoubleClick, args.NewValue),
                x => x.UninstallerListDoubleClickAction, this);

            SettingsChoices.AddLanguages(comboBoxLanguage);
            _settings.Subscribe((_, args) => SettingsChoices.SelectLanguage(comboBoxLanguage, args.NewValue),
                x => x.Language, this);

            _settings.Subscribe(BackupSettingChanged, x => x.BackupLeftovers, this);
            _settings.BindProperty(directorySelectBoxBackup,
                box => box.DirectoryPath, nameof(directorySelectBoxBackup.DirectoryPathChanged),
                settings => settings.BackupLeftoversDirectory, this);

            // The displayed language may be a fallback for a more specific saved locale.
            _initialLanguage = _settings.Settings.Language;
            _settings.SendUpdates(this);
        }

        private void button2_Click(object sender, EventArgs e)
        {
            Close();

            _restartRequested = !string.Equals(_initialLanguage, _settings.Settings.Language, StringComparison.OrdinalIgnoreCase);
        }

        private void checkBoxEnableExternal_CheckedChanged(object sender, EventArgs e)
        {
            splitContainer1.Enabled = checkBoxEnableExternal.Checked;


        }

        private void comboBoxJunk_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (comboBoxJunk.SelectedItem is Choice<YesNoAsk> wrapper)
            {
                _settings.Settings.MessagesRemoveJunk = wrapper.Value;
            }
        }

        private void comboBoxLanguage_SelectionChangeCommitted(object sender, EventArgs e)
        {
            // A programmatic selection may only reflect the closest installed translation.
            var chosen = comboBoxLanguage.SelectedItem switch
            {
                Choice<CultureInfo> language => language.Value.Name,
                string => string.Empty,
                _ => null
            };
            if (chosen == null || chosen == _settings.Settings.Language) return;
            _settings.Settings.Language = chosen;
        }

        private void comboBoxRestore_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (comboBoxRestore.SelectedItem is Choice<YesNoAsk> wrapper)
            {
                _settings.Settings.MessagesRestorePoints = wrapper.Value;
            }
        }

        private void SettingsWindow_FormClosing(object sender, FormClosingEventArgs e)
        {
            _settings.RemoveHandlers(this);
        }

        private void tabControl_SelectedIndexChanged(object sender, EventArgs e)
        {
        }

        private void radioButtonBackup_CheckedChanged(object sender, EventArgs e)
        {
            directorySelectBoxBackup.Enabled = false;

            if (radioButtonBackupAsk.Checked)
                _settings.Settings.BackupLeftovers = YesNoAsk.Ask;
            else if (radioButtonBackupAuto.Checked)
            {
                _settings.Settings.BackupLeftovers = YesNoAsk.Yes;
                directorySelectBoxBackup.Enabled = true;
            }
            else if (radioButtonBackupNever.Checked)
                _settings.Settings.BackupLeftovers = YesNoAsk.No;
            else
                throw new InvalidOperationException();
        }

        private void BackupSettingChanged(object? sender, SettingChangedEventArgs<YesNoAsk> args)
        {
            switch (args.NewValue)
            {
                case YesNoAsk.Ask:
                    radioButtonBackupAsk.Checked = true;
                    break;
                case YesNoAsk.Yes:
                    radioButtonBackupAuto.Checked = true;
                    break;
                case YesNoAsk.No:
                    radioButtonBackupNever.Checked = true;
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(args), args.NewValue, "Unknown value");
            }
        }

        private void comboBoxDoubleClick_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (comboBoxDoubleClick.SelectedItem is Choice<UninstallerListDoubleClickAction> wrapper)
            {
                _settings.Settings.UninstallerListDoubleClickAction = wrapper.Value;
            }
        }
    }
}