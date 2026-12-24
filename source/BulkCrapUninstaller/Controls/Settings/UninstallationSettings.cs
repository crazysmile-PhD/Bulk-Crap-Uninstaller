/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using System;
using System.ComponentModel;
using System.Globalization;
using System.Drawing;
using System.Windows.Forms;
using Klocman;
using Klocman.Binding.Settings;
using Klocman.IO;

namespace BulkCrapUninstaller.Controls
{
    internal sealed class UninstallationSettings : UserControl
    {
        private static readonly ComponentResourceManager Captions = new(typeof(UninstallationSettings));
        private readonly CheckBox checkBoxShutdown = Option(nameof(checkBoxShutdown));
        private readonly CheckBox checkBoxRestorePoint = Option(nameof(checkBoxRestorePoint));
        private readonly CheckBox checkBoxBatchSortQuiet = Option(nameof(checkBoxBatchSortQuiet));
        private readonly CheckBox checkBoxDiisableProtection = Option(nameof(checkBoxDiisableProtection));
        private readonly CheckBox checkBoxSimulate = Option(nameof(checkBoxSimulate));
        private readonly CheckBox checkBoxRetryQuiet = Option(nameof(checkBoxRetryQuiet));
        private readonly CheckBox checkBoxAutoKillQuiet = Option(nameof(checkBoxAutoKillQuiet));
        private readonly CheckBox checkBoxAutoDaemon = Option(nameof(checkBoxAutoDaemon));
        private readonly CheckBox checkBoxGenerate = Option(nameof(checkBoxGenerate));
        private readonly CheckBox checkBoxGenerateStuck = Option(nameof(checkBoxGenerateStuck));
        private readonly CheckBox checkBoxConcurrent = Option(nameof(checkBoxConcurrent));
        private readonly CheckBox checkBoxConcurrentOneLoud = Option(nameof(checkBoxConcurrentOneLoud));
        private readonly CheckBox checkBoxManualNoCollisionProtection = Option(nameof(checkBoxManualNoCollisionProtection));
        private readonly NumericUpDown numericUpDownMaxConcurrent = new()
        {
            Minimum = 2, Maximum = 10, Value = 2, Width = 88, AccessibleName = Caption("label2")
        };
        private bool _bound;

        private static string Caption(string key) =>
            Captions.GetString(key + ".Text", CultureInfo.CurrentUICulture) ?? key;

        private static CheckBox Option(string name) => new()
        {
            Name = name, Text = Caption(name), MinimumSize = new Size(0, 38), Margin = Padding.Empty,
            AutoSize = true, Dock = DockStyle.Top, UseVisualStyleBackColor = true
        };

        private static GroupBox Group(string name, params Control[] controls)
        {
            var group = new GroupBox
            {
                Text = Caption(name), AutoSize = true, Dock = DockStyle.Top,
                AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(12, 6, 12, 8)
            };
            for (var i = controls.Length - 1; i >= 0; i--)
            {
                controls[i].TabIndex = i;
                group.Controls.Add(controls[i]);
            }
            return group;
        }

        public UninstallationSettings() : this(false) { }

        internal UninstallationSettings(bool reviewing)
        {
            SuspendLayout();
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96, 96);
            var limit = new FlowLayoutPanel { FlowDirection = FlowDirection.LeftToRight, AutoSize = true, Dock = DockStyle.Top };
            limit.Controls.Add(new Label { AutoSize = true, Text = Caption("label2"), Anchor = AnchorStyles.Left });
            limit.Controls.Add(numericUpDownMaxConcurrent);
            checkBoxGenerateStuck.Padding = new Padding(24, 0, 0, 0);
            checkBoxRestorePoint.Visible = !reviewing;
            var general = Group("groupBox2", checkBoxShutdown, checkBoxRestorePoint, checkBoxBatchSortQuiet,
                checkBoxSimulate, checkBoxDiisableProtection);
            var quiet = Group("groupBox1", checkBoxRetryQuiet, checkBoxAutoKillQuiet, checkBoxAutoDaemon,
                checkBoxGenerate, checkBoxGenerateStuck);
            var parallel = Group("groupBox3", checkBoxConcurrent, limit, checkBoxConcurrentOneLoud,
                checkBoxManualNoCollisionProtection);
            general.TabIndex = 0;
            quiet.TabIndex = 1;
            parallel.TabIndex = 2;
            Controls.Add(parallel);
            Controls.Add(quiet);
            Controls.Add(general);
            ResumeLayout(true);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);

            if (DesignMode || _bound) return;
            _bound = true;

            var sb = Properties.Settings.Default.SettingBinder;


            sb.BindControl(checkBoxShutdown, settings => settings.UninstallPreventShutdown, this);

            checkBoxRestorePoint.Enabled = SysRestore.SysRestoreAvailable();
            sb.Bind(x => checkBoxRestorePoint.Checked = x != YesNoAsk.No, () => checkBoxRestorePoint.Checked &&  sb.Settings.MessagesRestorePoints != YesNoAsk.No ? sb.Settings.MessagesRestorePoints : checkBoxRestorePoint.Checked ? YesNoAsk.Ask : YesNoAsk.No,
                    eh => checkBoxRestorePoint.CheckedChanged += eh, eh => checkBoxRestorePoint.CheckedChanged -= eh,
                    settings => settings.MessagesRestorePoints, this);

            sb.BindControl(checkBoxConcurrent, settings => settings.UninstallConcurrency, this);

            sb.Subscribe((_, args) =>
            {
                numericUpDownMaxConcurrent.Enabled = args.NewValue;
                checkBoxConcurrentOneLoud.Enabled = args.NewValue;
                checkBoxManualNoCollisionProtection.Enabled = args.NewValue;
            }, settings => settings.UninstallConcurrency, this);

            sb.BindControl(checkBoxConcurrentOneLoud, settings => settings.UninstallConcurrentOneLoud, this);
            sb.BindControl(checkBoxManualNoCollisionProtection, settings => settings.UninstallConcurrentDisableManualCollisionProtection, this);

            sb.Subscribe(OnMaxCountChanged, settings => settings.UninstallConcurrentMaxCount, this);
            numericUpDownMaxConcurrent.ValueChanged += NumericUpDownMaxConcurrentOnValueChanged;

            sb.BindControl(checkBoxBatchSortQuiet, x => x.AdvancedIntelligentUninstallerSorting, this);
            sb.BindControl(checkBoxDiisableProtection, x => x.AdvancedDisableProtection, this);
            sb.BindControl(checkBoxSimulate, x => x.AdvancedSimulate, this);

            sb.BindControl(checkBoxAutoKillQuiet, x => x.QuietAutoKillStuck, this);
            sb.BindControl(checkBoxRetryQuiet, x => x.QuietRetryFailedOnce, this);
            sb.BindControl(checkBoxGenerate, x => x.QuietAutomatization, this);
            sb.BindControl(checkBoxGenerateStuck, x => x.QuietAutomatizationKillStuck, this);
            sb.BindControl(checkBoxAutoDaemon, x => x.QuietUseDaemon, this);

            sb.Subscribe((sender, args) => checkBoxGenerateStuck.Enabled = args.NewValue, settings => settings.QuietAutomatization, this);

            sb.Subscribe(
                (x, y) => checkBoxSimulate.ForeColor = y.NewValue ? Color.OrangeRed : SystemColors.ControlText,
                x => x.AdvancedSimulate, this);

            sb.SendUpdates(this);
            Disposed += (x, y) => sb.RemoveHandlers(this);
        }

        private void NumericUpDownMaxConcurrentOnValueChanged(object? sender, EventArgs eventArgs)
        {
            Properties.Settings.Default.UninstallConcurrentMaxCount = (int)numericUpDownMaxConcurrent.Value;
        }

        private void OnMaxCountChanged(object? sender, SettingChangedEventArgs<int> args)
        {
            numericUpDownMaxConcurrent.Value = Math.Clamp(args.NewValue, numericUpDownMaxConcurrent.Minimum, numericUpDownMaxConcurrent.Maximum);
        }
    }
}
