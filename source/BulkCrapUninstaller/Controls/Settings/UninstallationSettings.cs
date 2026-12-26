#nullable enable
using System;
using System.ComponentModel;
using System.Globalization;
using System.Drawing;
using System.Windows.Forms;
using Klocman;
using Klocman.IO;

namespace BulkCrapUninstaller.Controls
{
    internal sealed class UninstallationSettings : UserControl
    {
        private static readonly ComponentResourceManager Captions = new(typeof(UninstallationSettings));
        private static string Caption(string key) =>
            Captions.GetString(key + ".Text", CultureInfo.CurrentUICulture) ?? key;

        private static CheckBox Option(string name) => new()
        {
            Name = name, Text = Caption(name), MinimumSize = new Size(0, 38), Margin = Padding.Empty,
            AutoSize = true, Dock = DockStyle.Top, UseVisualStyleBackColor = true
        };

        private static GroupBox Group(string name, params Control?[] controls)
        {
            var group = new GroupBox
            {
                Text = Caption(name), AutoSize = true, Dock = DockStyle.Top,
                AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(12, 6, 12, 8)
            };
            for (var i = controls.Length - 1; i >= 0; i--)
            {
                if (controls[i] is not { } control) continue;
                control.TabIndex = i;
                group.Controls.Add(control);
            }
            return group;
        }

        public UninstallationSettings() : this(false) { }

        internal UninstallationSettings(bool reviewing)
        {
            SuspendLayout();
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96, 96);
            var preventShutdown = Option("checkBoxShutdown");
            var restore = Option("checkBoxRestorePoint");
            var sort = Option("checkBoxBatchSortQuiet");
            var disableProtection = Option("checkBoxDiisableProtection");
            var simulate = Option("checkBoxSimulate");
            var deepCleanup = Option("checkBoxDeepCleanup");
            var autoClean = Option("checkBoxAutoCleanVerifiedFiles");
            var registry = Option("checkBoxAutoCleanVerifiedRegistry");
            var profile = reviewing ? null : Option("checkBoxCleanProfileData");
            var retry = Option("checkBoxRetryQuiet");
            var generate = Option("checkBoxGenerate");
            var concurrent = Option("checkBoxConcurrent");
            var oneLoud = Option("checkBoxConcurrentOneLoud");
            var count = new NumericUpDown
            {
                Minimum = 2, Maximum = 10, Value = 2, Width = 88, AccessibleName = Caption("label2")
            };
            var limit = new FlowLayoutPanel { FlowDirection = FlowDirection.LeftToRight, AutoSize = true, Dock = DockStyle.Top };
            limit.Controls.Add(new Label { AutoSize = true, Text = count.AccessibleName, Anchor = AnchorStyles.Left });
            limit.Controls.Add(count);
            restore.Visible = !reviewing;
            var general = Group("groupBox2", preventShutdown, restore, sort, deepCleanup, autoClean, profile,
                registry, simulate, disableProtection);
            var quiet = Group("groupBox1", retry, generate);
            var parallel = Group("groupBox3", concurrent, limit, oneLoud);
            general.TabIndex = 0;
            quiet.TabIndex = 1;
            parallel.TabIndex = 2;
            Controls.Add(parallel);
            Controls.Add(quiet);
            Controls.Add(general);
            ResumeLayout(true);
            Load += BindSettings;

            void BindSettings(object? sender, EventArgs args)
            {
                Load -= BindSettings;
                if (DesignMode) return;
                var binder = Properties.Settings.Default.SettingBinder;
                Disposed += (_, _) => binder.RemoveHandlers(this);

                binder.BindControl(preventShutdown, x => x.UninstallPreventShutdown, this);
                binder.BindControl(sort, x => x.AdvancedIntelligentUninstallerSorting, this);
                binder.BindControl(disableProtection, x => x.AdvancedDisableProtection, this);
                binder.BindControl(simulate, x => x.AdvancedSimulate, this);
                binder.BindControl(deepCleanup, x => x.DeepCleanup, this);
                binder.BindControl(autoClean, x => x.AutoCleanVerifiedFiles, this);
                binder.BindControl(registry, x => x.AutoCleanVerifiedRegistry, this);
                void EnableAutomaticCleanup(object? _, EventArgs __) =>
                    registry.Enabled = autoClean.Enabled = deepCleanup.Checked && !simulate.Checked;
                deepCleanup.CheckedChanged += EnableAutomaticCleanup;
                simulate.CheckedChanged += EnableAutomaticCleanup;
                EnableAutomaticCleanup(null, EventArgs.Empty);
                binder.BindControl(retry, x => x.QuietRetryFailedOnce, this);
                binder.BindControl(generate, x => x.GenerateQuietCommands, this);
                binder.BindControl(concurrent, x => x.UninstallConcurrency, this);
                binder.BindControl(oneLoud, x => x.UninstallConcurrentOneLoud, this);

                if (profile != null)
                {
                    binder.BindControl(profile, x => x.CleanProfileData, this);
                    void EnableProfile(object? _, EventArgs __) =>
                        profile.Enabled = deepCleanup.Checked && autoClean.Checked && !simulate.Checked;
                    autoClean.CheckedChanged += EnableProfile;
                    deepCleanup.CheckedChanged += EnableProfile;
                    simulate.CheckedChanged += EnableProfile;
                    EnableProfile(null, EventArgs.Empty);
                    restore.Enabled = SysRestore.SysRestoreAvailable();
                    binder.Bind(value => restore.Checked = value != YesNoAsk.No,
                        () => !restore.Checked ? YesNoAsk.No :
                            binder.Settings.MessagesRestorePoints == YesNoAsk.Yes ? YesNoAsk.Yes : YesNoAsk.Ask,
                        handler => restore.CheckedChanged += handler, handler => restore.CheckedChanged -= handler,
                        x => x.MessagesRestorePoints, this);
                }

                binder.Subscribe((_, change) => oneLoud.Enabled = count.Enabled = change.NewValue,
                    x => x.UninstallConcurrency, this);
                binder.Bind(value => count.Value = Math.Clamp(value, count.Minimum, count.Maximum), () => (int)count.Value,
                    handler => count.ValueChanged += handler, handler => count.ValueChanged -= handler,
                    x => x.UninstallConcurrentMaxCount, this);
                binder.Subscribe((_, change) => simulate.ForeColor = change.NewValue ? Color.OrangeRed : SystemColors.ControlText,
                    x => x.AdvancedSimulate, this);
                binder.SendUpdates(this);
            }
        }
    }
}
