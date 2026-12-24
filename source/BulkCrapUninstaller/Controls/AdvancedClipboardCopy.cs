/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using BulkCrapUninstaller.Functions;
using UninstallTools;

namespace BulkCrapUninstaller.Controls
{
    internal sealed partial class AdvancedClipboardCopy : UserControl
    {
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public IEnumerable<ApplicationUninstallerEntry> Targets { get; set; } = [];

        public AdvancedClipboardCopy()
        {
            InitializeComponent();

            comboBoxInsert.Items.AddRange(ApplicationProperty.All.OrderBy(p => p.DisplayName, StringComparer.CurrentCulture)
                .Select(static field => new Choice<ApplicationProperty>(field, static p => $"{{{p.Id}}} – {p.DisplayName}"))
                .ToArray());
            comboBoxInsert.SelectedIndex = 0;
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string PatternText
        {
            get { return textBoxPatternInput.Text; }
            set { textBoxPatternInput.Text = value; }
        }

        public string Result { get; private set; } = string.Empty;

        private void RefreshResult(object? sender, EventArgs e)
        {
            try
            {
                var pattern = checkBoxUnescape.Checked
                    ? Regex.Unescape(textBoxPatternInput.Text)
                    : textBoxPatternInput.Text;
                Result = ClipboardTemplate.Render(pattern, Targets);
                textBoxResults.Text = Result;
            }
            catch (Exception ex) when (ex is FormatException or RegexParseException)
            {
                Result = string.Empty;
                textBoxResults.Text = Properties.Localisable.MessageBoxes_Error_details + ex.Message;
            }
        }

        private void comboBox1_SelectedIndexChanged(object? sender, EventArgs e)
        {
            if (comboBoxInsert.SelectedIndex == 0) return;
            if (comboBoxInsert.SelectedItem is Choice<ApplicationProperty> item)
                textBoxPatternInput.SelectedText = $"{{{item.Value.Id}}}";
            comboBoxInsert.SelectedIndex = 0;
        }

        private void checkBox1_CheckedChanged(object? sender, EventArgs e)
        {
            RefreshResult(sender, e);
        }

        private void buttonHelp_Click(object? sender, EventArgs e)
        {
            MessageBoxes.DisplayHelp();
        }
    }
}