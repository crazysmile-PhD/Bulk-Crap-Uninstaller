/*
 * ColumnSelectionForm - A utility form that allows columns to be rearranged and/or hidden
 *
 * Author: Phillip Piper
 * Date: 1/04/2011 11:15 AM
 *
 * Change log:
 * 2013-04-21  JPP  - Fixed obscure bug in column re-ordered. Thanks to Edwin Chen.
 */

using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace BrightIdeasSoftware
{










    public partial class ColumnSelectionForm : Form
    {



        public ColumnSelectionForm()
        {
            InitializeComponent();
        }





        public void OpenOn(ObjectListView olv)
        {
            OpenOn(olv, olv.View);
        }







        public void OpenOn(ObjectListView olv, View view)
        {
            if (view != View.Details && view != View.Tile)
                return;

            InitializeForm(olv, view);
            if (ShowDialog() == DialogResult.OK) 
                Apply(olv, view);
        }






        protected void InitializeForm(ObjectListView olv, View view)
        {
            AllColumns = olv.AllColumns;
            RearrangableColumns = new List<OLVColumn>(AllColumns);
            foreach (OLVColumn col in RearrangableColumns) {
                if (view == View.Details)
                    MapColumnToVisible[col] = col.IsVisible;
                else
                    MapColumnToVisible[col] = col.IsTileViewColumn;
            }
            RearrangableColumns.Sort(new SortByDisplayOrder(this));

            objectListView1.BooleanCheckStateGetter = delegate(Object rowObject) {
                return MapColumnToVisible[(OLVColumn)rowObject];
            };

            objectListView1.BooleanCheckStatePutter = delegate(Object rowObject, bool newValue) {

                OLVColumn column = (OLVColumn)rowObject;
                if (!column.CanBeHidden) 
                    return true;

                MapColumnToVisible[column] = newValue;
                EnableControls();
                return newValue;
            };

            objectListView1.SetObjects(RearrangableColumns);
            EnableControls();
        }
        private List<OLVColumn> AllColumns = null;
        private List<OLVColumn> RearrangableColumns = new();
        private Dictionary<OLVColumn, bool> MapColumnToVisible = new();






        protected void Apply(ObjectListView olv, View view)
        {
            olv.Freeze();


            if (view == View.Details) {
                foreach (OLVColumn col in olv.AllColumns)
                    col.IsVisible = MapColumnToVisible[col];
            } else {
                foreach (OLVColumn col in olv.AllColumns)
                    col.IsTileViewColumn = MapColumnToVisible[col];
            }


            List<OLVColumn> visibleColumns = RearrangableColumns.FindAll(
                delegate(OLVColumn x) { return MapColumnToVisible[x]; });


            if (view == View.Details) {

                olv.ChangeToFilteredColumns(view);
                foreach (OLVColumn col in visibleColumns) {
                    col.DisplayIndex = visibleColumns.IndexOf((OLVColumn)col);
                    col.LastDisplayIndex = col.DisplayIndex;
                }
            } else {



                OLVColumn primaryColumn = AllColumns[0];
                visibleColumns.Remove(primaryColumn);

                olv.Columns.Clear();
                olv.Columns.Add(primaryColumn);
                olv.Columns.AddRange(visibleColumns.ToArray());
                olv.CalculateReasonableTileSize();
            }

            olv.Unfreeze();
        }

        #region Event handlers

        private void buttonMoveUp_Click(object sender, EventArgs e)
        {
            int selectedIndex = objectListView1.SelectedIndices[0];
            OLVColumn col = RearrangableColumns[selectedIndex];
            RearrangableColumns.RemoveAt(selectedIndex);
            RearrangableColumns.Insert(selectedIndex-1, col);

            objectListView1.BuildList();

            EnableControls();
        }

        private void buttonMoveDown_Click(object sender, EventArgs e)
        {
            int selectedIndex = objectListView1.SelectedIndices[0];
            OLVColumn col = RearrangableColumns[selectedIndex];
            RearrangableColumns.RemoveAt(selectedIndex);
            RearrangableColumns.Insert(selectedIndex + 1, col);

            objectListView1.BuildList();

            EnableControls();
        }

        private void buttonShow_Click(object sender, EventArgs e)
        {
            objectListView1.SelectedItem.Checked = true;
        }

        private void buttonHide_Click(object sender, EventArgs e)
        {
            objectListView1.SelectedItem.Checked = false;
        }

        private void buttonOK_Click(object sender, EventArgs e)
        {
            DialogResult = DialogResult.OK;
            Close();
        }

        private void buttonCancel_Click(object sender, EventArgs e)
        {
            DialogResult = DialogResult.Cancel;
            Close();
        }

        private void objectListView1_SelectionChanged(object sender, EventArgs e)
        {
            EnableControls();
        }

        #endregion

        #region Control enabling




        protected void EnableControls()
        {
            if (objectListView1.SelectedIndices.Count == 0) {
                buttonMoveUp.Enabled = false;
                buttonMoveDown.Enabled = false;
                buttonShow.Enabled = false;
                buttonHide.Enabled = false;
            } else {

                buttonMoveUp.Enabled = (objectListView1.SelectedIndices[0] != 0);
                buttonMoveDown.Enabled = (objectListView1.SelectedIndices[0] < (objectListView1.GetItemCount() - 1));

                OLVColumn selectedColumn = (OLVColumn)objectListView1.SelectedObject;


                buttonShow.Enabled = !MapColumnToVisible[selectedColumn] && selectedColumn.CanBeHidden;
                buttonHide.Enabled = MapColumnToVisible[selectedColumn] && selectedColumn.CanBeHidden;
            }
        }
        #endregion





        private class SortByDisplayOrder : IComparer<OLVColumn>
        {
            public SortByDisplayOrder(ColumnSelectionForm form)
            {
                Form = form;
            }
            private ColumnSelectionForm Form;

            #region IComparer<OLVColumn> Members

            int IComparer<OLVColumn>.Compare(OLVColumn x, OLVColumn y)
            {
                if (Form.MapColumnToVisible[x] && !Form.MapColumnToVisible[y])
                    return -1;

                if (!Form.MapColumnToVisible[x] && Form.MapColumnToVisible[y])
                    return 1;

                if (x.DisplayIndex == y.DisplayIndex)
                    return string.Compare(x.Text, y.Text, StringComparison.CurrentCultureIgnoreCase);
                else
                    return x.DisplayIndex - y.DisplayIndex;
            }

            #endregion
        }
    }
}
