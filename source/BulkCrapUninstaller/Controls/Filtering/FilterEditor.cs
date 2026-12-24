/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using System;
using System.ComponentModel;
using System.Linq;
using System.Windows.Forms;
using Klocman.Localising;
using UninstallTools;
using UninstallTools.Lists;

namespace BulkCrapUninstaller.Controls.Filtering
{
    internal sealed partial class FilterEditor : UserControl
    {
        public event EventHandler? FocusSearchTarget;
        private static readonly LocalisedEnumWrapper[] FilteringOptions =
            Enum.GetValues<ComparisonMethod>().Select(static x => new LocalisedEnumWrapper(x)).ToArray();
        private readonly ErrorProvider _errors;
        private FilterCondition? _targetFilterCondition;

        public FilterEditor()
        {
            InitializeComponent();
            _errors = new ErrorProvider()
            {
                ContainerControl = this,
                BlinkStyle = ErrorBlinkStyle.NeverBlink
            };

            comboBoxCompareMethod.Items.AddRange(FilteringOptions);
            comboBoxCompareMethod.SelectedIndex = 0;

            comboBox1.Items.Add(ApplicationProperty.AllPropertiesLabel);
            comboBox1.Items.AddRange(ApplicationProperty.FilterTargets.Values.OrderBy(p => p.DisplayName, StringComparer.CurrentCulture).ToArray());
            comboBox1.SelectedIndex = 0;

            textBoxFilterText.AutoCompleteCustomSource = new AutoCompleteStringCollection();
            textBoxFilterText.AutoCompleteMode = AutoCompleteMode.SuggestAppend;
            textBoxFilterText.AutoCompleteSource = AutoCompleteSource.CustomSource;
        }

        [Browsable(false)]
        [ReadOnly(true)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public FilterCondition? TargetFilterCondition
        {
            get => _targetFilterCondition;
            set
            {
                _targetFilterCondition = value;
                RefreshEditor();
            }
        }

        private void ShowValidation()
        {
            var message = _targetFilterCondition is { Enabled: true, IsValid: false } filter &&
                !string.IsNullOrEmpty(filter.FilterText)
                ? UninstallTools.Properties.Localisation.UninstallListEditor_InvalidFilter : string.Empty;
            textBoxFilterText.AccessibleDescription = message;
            _errors.SetError(textBoxFilterText, message);
        }

        private void RefreshEditor()
        {
            ShowValidation();
            if (_targetFilterCondition == null)
            {
                Enabled = false;
                textBoxFilterText.Text = string.Empty;
                checkBoxInvert.Checked = false;
                comboBox1.SelectedIndex = 0;
                comboBoxCompareMethod.SelectedIndex = 0;
                return;
            }
            Enabled = true;

            // The combo box sorts the translated labels. Its index is unrelated to the enum value.
            comboBoxCompareMethod.SelectedItem = FilteringOptions.First(option =>
                option.TargetEnum is ComparisonMethod method && method == _targetFilterCondition.ComparisonMethod);
            comboBox1.SelectedItem = string.IsNullOrEmpty(_targetFilterCondition.TargetPropertyId)
                ? comboBox1.Items[0]
                : ApplicationProperty.FilterTargets[_targetFilterCondition.TargetPropertyId];

            if (textBoxFilterText.Text != _targetFilterCondition.FilterText)
                textBoxFilterText.Text = _targetFilterCondition.FilterText;

            if (checkBoxInvert.Checked != _targetFilterCondition.InvertResults)
                checkBoxInvert.Checked = _targetFilterCondition.InvertResults;
        }

        internal TextBox TakeSearchField()
        {
            labelText.Visible = false;
            textBoxFilterText.Dock = DockStyle.None;
            textBoxFilterText.KeyDown += (_, e) =>
            {
                if (e.KeyCode is not (Keys.Escape or Keys.Enter)) return;
                e.SuppressKeyPress = true;
                if (e.KeyCode == Keys.Escape) textBoxFilterText.Clear();
                FocusSearchTarget?.Invoke(this, EventArgs.Empty);
            };
            return textBoxFilterText;
        }

        public event EventHandler? ComparisonMethodChanged;

        private void OnComparisonMethodChanged(object? sender, EventArgs e)
        {
            if (IsDisposed || Disposing || !Enabled) return;
            ShowValidation();
            ComparisonMethodChanged?.Invoke(sender, e);
        }

        public void FocusSearchbox()
        {
            textBoxFilterText.Focus();
            textBoxFilterText.SelectAll();
        }

        public void Search(string? searchStr, ComparisonMethod method, string? targetPropertyName = null, bool negate = false)
        {
            if (_targetFilterCondition == null) return;
            _targetFilterCondition.ComparisonMethod = method;
            _targetFilterCondition.InvertResults = negate;
            _targetFilterCondition.FilterText = searchStr;
            _targetFilterCondition.TargetPropertyId = targetPropertyName;

            RefreshEditor();
            OnComparisonMethodChanged(this, EventArgs.Empty);
        }

        private void comboBoxCompareMethod_SelectedIndexChanged(object? sender, EventArgs e)
        {
            if (comboBoxCompareMethod.SelectedItem is not LocalisedEnumWrapper { TargetEnum: ComparisonMethod method } ||
                _targetFilterCondition == null || _targetFilterCondition.ComparisonMethod == method)
                return;
            _targetFilterCondition.ComparisonMethod = method;
            OnComparisonMethodChanged(sender, e);
        }

        private void textBoxFilterText_TextChanged(object? sender, EventArgs e)
        {
            if (_targetFilterCondition == null || _targetFilterCondition.FilterText == textBoxFilterText.Text) return;

            _targetFilterCondition.FilterText = textBoxFilterText.Text;
            OnComparisonMethodChanged(sender, e);
        }

        private void checkBoxInvert_CheckedChanged(object? sender, EventArgs e)
        {
            if (_targetFilterCondition == null || _targetFilterCondition.InvertResults == checkBoxInvert.Checked) return;

            _targetFilterCondition.InvertResults = checkBoxInvert.Checked;
            OnComparisonMethodChanged(sender, e);
        }

        private void comboBox1_SelectedIndexChanged(object? sender, EventArgs e)
        {
            if (_targetFilterCondition == null)
                return;

            textBoxFilterText.AutoCompleteCustomSource.Clear();
            var target = comboBox1.SelectedItem as ApplicationProperty;
            if (target?.PossibleStrings is { } choices)
                textBoxFilterText.AutoCompleteCustomSource.AddRange(choices);

            var id = target?.Id ?? string.Empty;
            if (_targetFilterCondition.TargetPropertyId == id) return;
            _targetFilterCondition.TargetPropertyId = id;
            OnComparisonMethodChanged(sender, e);
        }
    }
}
