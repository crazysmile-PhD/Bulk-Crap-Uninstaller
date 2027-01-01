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

            BindFilter(null);
            filterEditor.ComparisonMethodChanged += OnFiltersChanged;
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

        internal void ShowValidation() => filterEditor.ShowValidation();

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
            var row = listView1.Items.Add(CreateRow(filter));
            row.Selected = true;
            row.EnsureVisible();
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

        private void OnSelectedFilterChanged(object? sender, EventArgs e) => BindFilter(CurrentlySelected);

        private void BindFilter(Filter? selection)
        {
            groupBoxFilterSettings.Enabled = splitContainer1.Panel2.Enabled = selection != null;
            textBoxFilterName.Text = selection?.Name ?? string.Empty;
            comboBoxFilterType.SelectedIndex = selection?.Exclude == true ? 1 : 0;
            PopulateConditions(selection);
        }

        private void PopulateConditions(Filter? selection)
        {
            filterEditor.TargetFilterCondition = null;
            listBoxConditions.Items.Clear();
            if (selection == null) return;

            listBoxConditions.Items.AddRange(selection.ComparisonEntries.AsEnumerable().Reverse().ToArray());
            if (listBoxConditions.Items.Count > 0) listBoxConditions.SelectedIndex = 0;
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

        private ListViewItem CreateRow(Filter filter) => new(new[]
        {
            filter.Name,
            FilterType(filter.Exclude),
            filter.ComparisonEntries.Count.ToString(CultureInfo.CurrentCulture)
        }) { Tag = filter };

        public void PopulateList()
        {
            // Clearing a ListView can drop its selection without raising SelectedIndexChanged.
            listView1.Items.Clear();
            BindFilter(null);
            if (CurrentList != null)
                listView1.Items.AddRange(CurrentList.Filters.Select(CreateRow).ToArray());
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
            selection.ComparisonEntries.Add(new FilterCondition());
            PopulateConditions(selection);
            OnFiltersChanged(sender, e);
        }

        private void toolStripButtonRemoveCondition_Click(object? sender, EventArgs e)
        {
            if (listBoxConditions.SelectedItem is not FilterCondition item) return;
            if (CurrentlySelected is not { } selection) return;
            selection.ComparisonEntries.Remove(item);
            PopulateConditions(selection);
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