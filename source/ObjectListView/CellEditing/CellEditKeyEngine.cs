/*
 * CellEditKeyEngine - A engine that allows the behaviour of arbitrary keys to be configured
 *
 * Author: Phillip Piper
 * Date: 3-March-2011 10:53 pm
 *
 * Change log:
 * v2.8
 * 2014-05-30  JPP  - When a row is disabled, skip over it when looking for another cell to edit
 * v2.5
 * 2012-04-14  JPP  - Fixed bug where, on a OLV with only a single editable column, tabbing
 *                    to change rows would edit the cell above rather than the cell below
 *                    the cell being edited.
 * 2.5
 * 2011-03-03  JPP  - First version
 * 
 * Copyright (C) 2011-2014 Phillip Piper
 *
 * This program is free software: you can redistribute it and/or modify
 * it under the terms of the GNU General Public License as published by
 * the Free Software Foundation, either version 3 of the License, or
 * (at your option) any later version.
 *
 * This program is distributed in the hope that it will be useful,
 * but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
 * GNU General Public License for more details.
 *
 * You should have received a copy of the GNU General Public License
 * along with this program.  If not, see <http://www.gnu.org/licenses/>.
 *
 * If you wish to use this code in a closed source application, please contact phillip.piper@gmail.com.
 */

using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace BrightIdeasSoftware {







    public enum CellEditAtEdgeBehaviour {



        Ignore,





        Wrap,






        ChangeColumn,






        ChangeRow,




        EndEdit
    };





    public enum CellEditCharacterBehaviour {



        Ignore,





        ChangeColumnLeft,





        ChangeColumnRight,





        ChangeRowUp,





        ChangeRowDown,




        CancelEdit,




        EndEdit,




        CustomVerb1,




        CustomVerb2,




        CustomVerb3,




        CustomVerb4,




        CustomVerb5,




        CustomVerb6,




        CustomVerb7,




        CustomVerb8,




        CustomVerb9,




        CustomVerb10,
    };




    public class CellEditKeyEngine {

        #region Public interface







        public virtual void SetKeyBehaviour(Keys key, CellEditCharacterBehaviour normalBehaviour, CellEditAtEdgeBehaviour atEdgeBehaviour) {
            CellEditKeyMap[key] = normalBehaviour;
            CellEditKeyAtEdgeBehaviourMap[key] = atEdgeBehaviour;
        }







        public virtual bool HandleKey(ObjectListView olv, Keys keyData) {
            if (olv == null) throw new ArgumentNullException("olv");

            CellEditCharacterBehaviour behaviour;
            if (!CellEditKeyMap.TryGetValue(keyData, out behaviour))
                return false;

            ListView = olv;

            switch (behaviour) {
            case CellEditCharacterBehaviour.Ignore:
                break;
            case CellEditCharacterBehaviour.CancelEdit:
                HandleCancelEdit();
                break;
            case CellEditCharacterBehaviour.EndEdit:
                HandleEndEdit();
                break;
            case CellEditCharacterBehaviour.ChangeColumnLeft:
            case CellEditCharacterBehaviour.ChangeColumnRight:
                HandleColumnChange(keyData, behaviour);
                break;
            case CellEditCharacterBehaviour.ChangeRowDown:
            case CellEditCharacterBehaviour.ChangeRowUp:
                HandleRowChange(keyData, behaviour);
                break;
            default:
                return HandleCustomVerb(keyData, behaviour);
            }

            return true;
        }
        
        #endregion

        #region Implementation properties





        protected ObjectListView ListView {
            get { return listView; }
            set { listView = value; }
        }
        private ObjectListView listView;




        protected OLVListItem ItemBeingEdited {
            get {
                return (ListView == null || ListView.CellEditEventArgs == null) ? null : ListView.CellEditEventArgs.ListViewItem;
            }
        }




        protected int SubItemIndexBeingEdited {
            get {
                return (ListView == null || ListView.CellEditEventArgs == null) ? -1 : ListView.CellEditEventArgs.SubItemIndex;
            }
        }




        protected IDictionary<Keys, CellEditCharacterBehaviour> CellEditKeyMap {
            get {
                if (cellEditKeyMap == null)
                    InitializeCellEditKeyMaps();
                return cellEditKeyMap;
            }
            set {
                cellEditKeyMap = value;
            }
        }
        private IDictionary<Keys, CellEditCharacterBehaviour> cellEditKeyMap;





        protected IDictionary<Keys, CellEditAtEdgeBehaviour> CellEditKeyAtEdgeBehaviourMap {
            get {
                if (cellEditKeyAtEdgeBehaviourMap == null)
                    InitializeCellEditKeyMaps();
                return cellEditKeyAtEdgeBehaviourMap;
            }
            set {
                cellEditKeyAtEdgeBehaviourMap = value;
            }
        }
        private IDictionary<Keys, CellEditAtEdgeBehaviour> cellEditKeyAtEdgeBehaviourMap;

        #endregion

        #region Initialization




        protected virtual void InitializeCellEditKeyMaps() {
            cellEditKeyMap = new Dictionary<Keys, CellEditCharacterBehaviour>();
            cellEditKeyMap[Keys.Escape] = CellEditCharacterBehaviour.CancelEdit;
            cellEditKeyMap[Keys.Return] = CellEditCharacterBehaviour.EndEdit;
            cellEditKeyMap[Keys.Enter] = CellEditCharacterBehaviour.EndEdit;
            cellEditKeyMap[Keys.Tab] = CellEditCharacterBehaviour.ChangeColumnRight;
            cellEditKeyMap[Keys.Tab | Keys.Shift] = CellEditCharacterBehaviour.ChangeColumnLeft;
            cellEditKeyMap[Keys.Left | Keys.Alt] = CellEditCharacterBehaviour.ChangeColumnLeft;
            cellEditKeyMap[Keys.Right | Keys.Alt] = CellEditCharacterBehaviour.ChangeColumnRight;
            cellEditKeyMap[Keys.Up | Keys.Alt] = CellEditCharacterBehaviour.ChangeRowUp;
            cellEditKeyMap[Keys.Down | Keys.Alt] = CellEditCharacterBehaviour.ChangeRowDown;

            cellEditKeyAtEdgeBehaviourMap = new Dictionary<Keys, CellEditAtEdgeBehaviour>();
            cellEditKeyAtEdgeBehaviourMap[Keys.Tab] = CellEditAtEdgeBehaviour.Wrap;
            cellEditKeyAtEdgeBehaviourMap[Keys.Tab | Keys.Shift] = CellEditAtEdgeBehaviour.Wrap;
            cellEditKeyAtEdgeBehaviourMap[Keys.Left | Keys.Alt] = CellEditAtEdgeBehaviour.Wrap;
            cellEditKeyAtEdgeBehaviourMap[Keys.Right | Keys.Alt] = CellEditAtEdgeBehaviour.Wrap;
            cellEditKeyAtEdgeBehaviourMap[Keys.Up | Keys.Alt] = CellEditAtEdgeBehaviour.ChangeColumn;
            cellEditKeyAtEdgeBehaviourMap[Keys.Down | Keys.Alt] = CellEditAtEdgeBehaviour.ChangeColumn;
        }

        #endregion

        #region Command handling




        protected virtual void HandleEndEdit() {
            ListView.PossibleFinishCellEditing();
        }




        protected virtual void HandleCancelEdit() {
            ListView.CancelCellEdit();
        }







        protected virtual bool HandleCustomVerb(Keys keyData, CellEditCharacterBehaviour behaviour) {
            return false;
        }






        protected virtual void HandleRowChange(Keys keyData, CellEditCharacterBehaviour behaviour) {

            if (!ListView.PossibleFinishCellEditing())
                return;

            OLVListItem olvi = ItemBeingEdited;
            int subItemIndex = SubItemIndexBeingEdited;
            bool isGoingUp = behaviour == CellEditCharacterBehaviour.ChangeRowUp;



            OLVListItem adjacentOlvi = GetAdjacentItemOrNull(olvi, isGoingUp);
            if (adjacentOlvi != null) {
                StartCellEditIfDifferent(adjacentOlvi, subItemIndex);
                return;
            }


            CellEditAtEdgeBehaviour atEdgeBehaviour;
            if (!CellEditKeyAtEdgeBehaviourMap.TryGetValue(keyData, out atEdgeBehaviour))
                atEdgeBehaviour = CellEditAtEdgeBehaviour.Wrap;
            switch (atEdgeBehaviour) {
            case CellEditAtEdgeBehaviour.Ignore:
                break;
            case CellEditAtEdgeBehaviour.EndEdit:
                ListView.PossibleFinishCellEditing();
                break;
            case CellEditAtEdgeBehaviour.Wrap:
                adjacentOlvi = GetAdjacentItemOrNull(null, isGoingUp);
                StartCellEditIfDifferent(adjacentOlvi, subItemIndex);
                break;
            case CellEditAtEdgeBehaviour.ChangeColumn:

                List<OLVColumn> editableColumnsInDisplayOrder = EditableColumnsInDisplayOrder;
                int displayIndex = Math.Max(0, editableColumnsInDisplayOrder.IndexOf(ListView.GetColumn(subItemIndex)));
                if (isGoingUp)
                    displayIndex = (editableColumnsInDisplayOrder.Count + displayIndex - 1) % editableColumnsInDisplayOrder.Count;
                else
                    displayIndex = (displayIndex + 1) % editableColumnsInDisplayOrder.Count;
                subItemIndex = editableColumnsInDisplayOrder[displayIndex].Index;


                adjacentOlvi = GetAdjacentItemOrNull(null, isGoingUp);
                StartCellEditIfDifferent(adjacentOlvi, subItemIndex);
                break;
            }
        }






        protected virtual void HandleColumnChange(Keys keyData, CellEditCharacterBehaviour behaviour)
        {

            if (!ListView.PossibleFinishCellEditing())
                return;


            if (ListView.View != View.Details)
                return;

            List<OLVColumn> editableColumns = EditableColumnsInDisplayOrder;
            OLVListItem olvi = ItemBeingEdited;
            int displayIndex = Math.Max(0,
                editableColumns.IndexOf(ListView.GetColumn(SubItemIndexBeingEdited)));
            bool isGoingLeft = behaviour == CellEditCharacterBehaviour.ChangeColumnLeft;


            if ((isGoingLeft && displayIndex == 0) ||
                (!isGoingLeft && displayIndex == editableColumns.Count - 1))
            {

                CellEditAtEdgeBehaviour atEdgeBehaviour;
                if (!CellEditKeyAtEdgeBehaviourMap.TryGetValue(keyData, out atEdgeBehaviour))
                    atEdgeBehaviour = CellEditAtEdgeBehaviour.Wrap;
                switch (atEdgeBehaviour)
                {
                    case CellEditAtEdgeBehaviour.Ignore:
                        return;
                    case CellEditAtEdgeBehaviour.EndEdit:
                        HandleEndEdit();
                        return;
                    case CellEditAtEdgeBehaviour.ChangeRow:
                    case CellEditAtEdgeBehaviour.Wrap:
                        if (atEdgeBehaviour == CellEditAtEdgeBehaviour.ChangeRow)
                            olvi = GetAdjacentItem(olvi, isGoingLeft && displayIndex == 0);
                        if (isGoingLeft)
                            displayIndex = editableColumns.Count - 1;
                        else
                            displayIndex = 0;
                        break;
                }
            }
            else
            {
                if (isGoingLeft)
                    displayIndex -= 1;
                else
                    displayIndex += 1;
            }

            int subItemIndex = editableColumns[displayIndex].Index;
            StartCellEditIfDifferent(olvi, subItemIndex);
        }

        #endregion

        #region Utilities






        protected void StartCellEditIfDifferent(OLVListItem olvi, int subItemIndex) {
            if (ItemBeingEdited == olvi && SubItemIndexBeingEdited == subItemIndex)
                return;

            ListView.EnsureVisible(olvi.Index);
            ListView.StartCellEdit(olvi, subItemIndex);
        }








        protected OLVListItem GetAdjacentItemOrNull(OLVListItem olvi, bool up) {
            OLVListItem item = up ? ListView.GetPreviousItem(olvi) : ListView.GetNextItem(olvi);
            while (item != null && !item.Enabled)
                item = up ? ListView.GetPreviousItem(item) : ListView.GetNextItem(item);
            return item;
        }







        protected OLVListItem GetAdjacentItem(OLVListItem olvi, bool up) {
            return GetAdjacentItemOrNull(olvi, up) ?? GetAdjacentItemOrNull(null, up);
        }




        protected List<OLVColumn> EditableColumnsInDisplayOrder {
            get {
                List<OLVColumn> editableColumnsInDisplayOrder = new List<OLVColumn>();
                foreach (OLVColumn x in ListView.ColumnsInDisplayOrder)
                    if (x.IsEditable)
                        editableColumnsInDisplayOrder.Add(x);
                return editableColumnsInDisplayOrder;
            }
        }

        #endregion
    }
}
