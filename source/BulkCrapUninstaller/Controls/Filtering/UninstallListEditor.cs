/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using System;
using System.Globalization;
using System.IO;
using System.ComponentModel;
using System.Linq;
using System.Windows.Forms;
using Klocman.Forms.Tools;
using UninstallTools.Lists;

namespace BulkCrapUninstaller.Controls.Filtering
{
    internal sealed partial class UninstallListEditor : UserControl
    {
        private UninstallList? _currentList;

        public UninstallListEditor()
        {
            InitializeComponent();

            comboBoxFilterType.SelectedIndex = 0;

            filterEditor.ComparisonMethodChanged += OnFiltersChanged;

            groupBoxFilterSettings.Enabled = false;
            splitContainer1.Panel2.Enabled = false;
            filterEditor.TargetFilterCondition = null;
        }

        [ReadOnly(true)]
        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public UninstallList? CurrentList
        {
            get { return _currentList; }
            set
            {
                _currentList = value;
                Enabled = _currentList != null;
                PopulateList();
                CurrentListChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        private Filter? CurrentlySelected
        {
            get
            {
                if (listView1.SelectedItems.Count <= 0)
                    return null;
                return listView1.SelectedItems[0].Tag as Filter;
            }
        }

        public event EventHandler? CurrentListChanged;

        private void buttonAdd_Click(object? sender, EventArgs e)
        {
            if (CurrentList == null) return;
            var filter = new Filter();
            filter.ComparisonEntries.Add(new FilterCondition());
            CurrentList.Add(filter);
            PopulateList();
            listView1.Items[^1].Selected = true;
            listView1.Items[^1].EnsureVisible();
            filterEditor.FocusSearchbox();
            OnFiltersChanged(sender, e);
        }

        private void buttonImport_Click(object? sender, EventArgs e)
        {
            openFileDialog.ShowDialog(this);
        }

        private void buttonRemove_Click(object? sender, EventArgs e)
        {
            var item = CurrentlySelected;
            if (item == null || CurrentList == null) return;

            CurrentList.Filters.Remove(item);
            PopulateList();
            OnFiltersChanged(sender, e);
        }

        private void OnSelectedFilterChanged(object? sender, EventArgs e)
        {
            var selection = CurrentlySelected;
            if (selection != null)
            {
                textBoxFilterName.Text = selection.Name;
                comboBoxFilterType.SelectedIndex = selection.Exclude ? 1 : 0;

                splitContainer1.Panel2.Enabled = true;
                groupBoxFilterSettings.Enabled = true;
            }
            else
            {
                groupBoxFilterSettings.Enabled = false;
                splitContainer1.Panel2.Enabled = false;
            }

            PopulateConditions();
        }

        private void PopulateConditions()
        {
            filterEditor.TargetFilterCondition = null;
            listBoxConditions.SelectedItem = null;
            listBoxConditions.Items.Clear();

            var selection = CurrentlySelected;
            if (selection?.ComparisonEntries != null)
            {
                groupBoxConditions.Enabled = true;
                listBoxConditions.Items.AddRange(selection.ComparisonEntries.AsEnumerable().Reverse().ToArray());
                if (listBoxConditions.Items.Count > 0) listBoxConditions.SelectedIndex = 0;
            }
            else
            {
                groupBoxConditions.Enabled = false;
            }
        }

        private void openFileDialog_FileOk(object? sender, CancelEventArgs e)
        {
            try
            {
                if (CurrentList == null) return;
                var imported = UninstallList.ReadFromFile(openFileDialog.FileName);
                if (!imported.Enabled) throw new InvalidDataException(UninstallTools.Properties.Localisation.UninstallListEditor_InvalidFilter);
                CurrentList.AddItems(imported.Filters);
                PopulateList();
                OnFiltersChanged(sender, e);
            }
            catch (Exception ex) when (Klocman.ExternalFailure.Path(ex) || ex is InvalidDataException)
            {
                PremadeDialogs.GenericError(ex);
                e.Cancel = true;
            }
        }

        private string FilterType(bool exclude) => comboBoxFilterType.GetItemText(comboBoxFilterType.Items[exclude ? 1 : 0]) ?? string.Empty;

        public void PopulateList()
        {
            groupBoxConditions.Enabled = false;
            listView1.Items.Clear();

            textBoxFilterName.Text = string.Empty;
            comboBoxFilterType.SelectedIndex = 0;

            if (CurrentList == null)
                return;

            listView1.Items.AddRange(CurrentList.Filters.Select(x => new ListViewItem(
                new[]
                {
                    x.Name,
                    FilterType(x.Exclude),
                    x.ComparisonEntries.Count.ToString(CultureInfo.CurrentCulture)
                })
            { Tag = x }).ToArray());
        }

        private void OnFiltersChanged(object? sender, EventArgs e)
        {
            if (listBoxConditions.SelectedIndex is >= 0 and var selected && filterEditor.TargetFilterCondition is { } condition)
                listBoxConditions.Items[selected] = condition;
            RefreshSelectedFilter();
            FiltersChanged?.Invoke(sender, e);
        }

        public event EventHandler? FiltersChanged;

        private void RefreshSelectedFilter()
        {
            if (listView1.SelectedItems.Count <= 0)
                return;

            var item = listView1.SelectedItems[0];
            if (CurrentlySelected is not { } tag) return;

            item.SubItems[0].Text = tag.Name;
            item.SubItems[1].Text = FilterType(tag.Exclude);
            item.SubItems[2].Text = tag.ComparisonEntries.Count.ToString(CultureInfo.CurrentCulture);
            item.EnsureVisible();
        }

        private void listBox1_SelectedIndexChanged(object? sender, EventArgs e)
        {
            if (listBoxConditions.SelectedItem is not FilterCondition item)
            {
                filterEditor.TargetFilterCondition = null;
            }
            else if (!ReferenceEquals(filterEditor.TargetFilterCondition, item))
            {
                filterEditor.TargetFilterCondition = item;
            }
        }

        private void toolStripButtonAddCondition_Click(object? sender, EventArgs e)
        {
            if (CurrentlySelected is not { } selection) return;
            filterEditor.TargetFilterCondition = null;
            selection.ComparisonEntries.Add(new FilterCondition());

            PopulateConditions();
            OnFiltersChanged(sender, e);
        }

        private void toolStripButtonRemoveCondition_Click(object? sender, EventArgs e)
        {
            if (listBoxConditions.SelectedItem is not FilterCondition item) return;
            if (CurrentlySelected is not { } selection) return;
            filterEditor.TargetFilterCondition = null;
            selection.ComparisonEntries.Remove(item);
            PopulateConditions();
            OnFiltersChanged(sender, e);
        }

        private void textBoxFilterName_TextChanged(object? sender, EventArgs e)
        {
            if (CurrentlySelected is not { } selection || selection.Name == textBoxFilterName.Text) return;
            selection.Name = textBoxFilterName.Text;
            OnFiltersChanged(sender, e);
        }

        private void comboBoxFilterType_SelectedIndexChanged(object? sender, EventArgs e)
        {
            var exclude = comboBoxFilterType.SelectedIndex != 0;
            if (CurrentlySelected is not { } selection || selection.Exclude == exclude) return;
            selection.Exclude = exclude;
            OnFiltersChanged(sender, e);
        }
    }
}