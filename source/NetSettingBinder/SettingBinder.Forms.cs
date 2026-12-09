using System;
using System.Configuration;
using System.Linq.Expressions;
using System.Windows.Forms;

namespace Klocman.Binding.Settings
{
    public partial class SettingBinder<TSettingClass> where TSettingClass : ApplicationSettingsBase
    {









        public void BindControl(ToolStripMenuItem sourceControl, Expression<Func<TSettingClass, bool>> targetSetting,
            object tag, bool clickingChangesChecked = true)
        {
            ArgumentNullException.ThrowIfNull(sourceControl);
            Bind(x => sourceControl.Checked = x, () => sourceControl.Checked,
                eh => sourceControl.CheckedChanged += eh, eh => sourceControl.CheckedChanged -= eh,
                targetSetting, tag);

            sourceControl.Click += (x, y) => sourceControl.Checked = !sourceControl.Checked;
        }









        public void BindControl(ToolStripButton sourceControl, Expression<Func<TSettingClass, bool>> targetSetting,
            object tag)
        {
            Bind(x => sourceControl.Checked = x, () => sourceControl.Checked,
                eh => sourceControl.CheckedChanged += eh, eh => sourceControl.CheckedChanged -= eh,
                targetSetting, tag);
        }









        public void BindControl(TextBox sourceControl, Expression<Func<TSettingClass, string>> targetSetting, object tag)
        {
            Bind(x => sourceControl.Text = x, () => sourceControl.Text,
                eh => sourceControl.TextChanged += eh, eh => sourceControl.TextChanged -= eh,
                targetSetting, tag);
        }









        public void BindControl(CheckBox sourceControl, Expression<Func<TSettingClass, bool>> targetSetting, object tag)
        {
            Bind(x => sourceControl.Checked = x, () => sourceControl.Checked,
                eh => sourceControl.CheckedChanged += eh, eh => sourceControl.CheckedChanged -= eh,
                targetSetting, tag);
        }










        public void BindControl(NumericUpDown sourceControl, Expression<Func<TSettingClass, decimal>> targetSetting,
            object tag)
        {
            Bind(x => sourceControl.Value = x, () => sourceControl.Value,
                eh => sourceControl.ValueChanged += eh, eh => sourceControl.ValueChanged -= eh,
                targetSetting, tag);
        }
    }
}
