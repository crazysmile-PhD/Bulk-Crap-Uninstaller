/*
 * Events - All the events that can be triggered within an ObjectListView.
 *
 * Author: Phillip Piper
 * Date: 17/10/2008 9:15 PM
 *
 * Change log:
 * v2.8.0
 * 2014-05-20   JPP  - Added IsHyperlinkEventArgs.IsHyperlink 
 * v2.6
 * 2012-04-17   JPP  - Added group state change and group expansion events
 * v2.5
 * 2010-08-08   JPP  - CellEdit validation and finish events now have NewValue property.
 * v2.4
 * 2010-03-04   JPP  - Added filtering events
 * v2.3
 * 2009-08-16   JPP  - Added group events
 * 2009-08-08   JPP  - Added HotItem event
 * 2009-07-24   JPP  - Added Hyperlink events
 *                   - Added Formatting events
 * v2.2.1
 * 2009-06-13   JPP  - Added Cell events
 *                   - Moved all event parameter blocks to this file.
 *                   - Added Handled property to AfterSearchEventArgs
 * v2.2
 * 2009-06-01   JPP  - Added ColumnToGroupBy and GroupByOrder to sorting events
                     - Gave all event descriptions
 * 2009-04-23   JPP  - Added drag drop events
 * v2.1
 * 2009-01-18   JPP  - Moved SelectionChanged event to this file
 * v2.0
 * 2008-12-06   JPP  - Added searching events
 * 2008-12-01   JPP  - Added secondary sort information to Before/AfterSorting events
 * 2008-10-17   JPP  - Separated from ObjectListView.cs
 * 
 * Copyright (C) 2006-2014 Phillip Piper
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
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;

namespace BrightIdeasSoftware
{







    public delegate void CellEditEventHandler(object sender, CellEditEventArgs e);

    public partial class ObjectListView
    {

        #region Events




        [Category("ObjectListView"),
        Description("This event is triggered after the control has done a search-by-typing action.")]
        public event EventHandler<AfterSearchingEventArgs> AfterSearching;




        [Category("ObjectListView"),
        Description("This event is triggered after the items in the list have been sorted.")]
        public event EventHandler<AfterSortingEventArgs> AfterSorting;








        [Category("ObjectListView"),
        Description("This event is triggered before the control does a search-by-typing action.")]
        public event EventHandler<BeforeSearchingEventArgs> BeforeSearching;








        [Category("ObjectListView"),
        Description("This event is triggered before the items in the list are sorted.")]
        public event EventHandler<BeforeSortingEventArgs> BeforeSorting;




        [Category("ObjectListView"),
        Description("This event is triggered after the groups are created.")]
        public event EventHandler<CreateGroupsEventArgs> AfterCreatingGroups;







        [Category("ObjectListView"),
        Description("This event is triggered before the groups are created.")]
        public event EventHandler<CreateGroupsEventArgs> BeforeCreatingGroups;








        [Category("ObjectListView"),
        Description("This event is triggered when the groups are just about to be created.")]
        public event EventHandler<CreateGroupsEventArgs> AboutToCreateGroups;




        [Category("ObjectListView"),
        Description("This event is triggered when the user left clicks a button.")]
        public event EventHandler<CellClickEventArgs> ButtonClick;










        [Category("ObjectListView"),
        Description("Can the user drop the currently dragged items at the current mouse location?")]
        public event EventHandler<OlvDropEventArgs> CanDrop;




        [Category("ObjectListView"),
        Description("This event is triggered cell edit operation has completely finished")]
        public event CellEditEventHandler CellEditFinished;








        [Category("ObjectListView"),
        Description("This event is triggered cell edit operation is finishing.")]
        public event CellEditEventHandler CellEditFinishing;






        [Category("ObjectListView"),
        Description("This event is triggered when cell edit is about to begin.")]
        public event CellEditEventHandler CellEditStarting;







        [Category("ObjectListView"),
        Description("This event is triggered when a cell editor is about to lose focus and its new contents need to be validated.")]
        public event CellEditEventHandler CellEditValidating;




        [Category("ObjectListView"),
        Description("This event is triggered when the user left clicks a cell.")]
        public event EventHandler<CellClickEventArgs> CellClick;




        [Category("ObjectListView"),
        Description("This event is triggered when the mouse is over a cell.")]
        public event EventHandler<CellOverEventArgs> CellOver;




        [Category("ObjectListView"),
        Description("This event is triggered when the user right clicks a cell.")]
        public event EventHandler<CellRightClickEventArgs> CellRightClick;




        [Category("ObjectListView"),
        Description("This event is triggered when a cell needs a tool tip.")]
        public event EventHandler<ToolTipShowingEventArgs> CellToolTipShowing;




        [Category("ObjectListView"),
        Description("This event is triggered when a checkbox is checked/unchecked on a subitem.")]
        public event EventHandler<SubItemCheckingEventArgs> SubItemChecking;




        [Category("ObjectListView"),
        Description("This event is triggered when the user right clicks a column header.")]
        public event ColumnRightClickEventHandler ColumnRightClick;





        [Category("ObjectListView"),
        Description("This event is triggered when the user dropped items onto the control.")]
        public event EventHandler<OlvDropEventArgs> Dropped;




        [Category("ObjectListView"),
        Description("This event is triggered when the control needs to filter its collection of objects.")]
        public event EventHandler<FilterEventArgs> Filter;




        [Category("ObjectListView"),
        Description("This event is triggered when a cell needs to be formatted.")]
        public event EventHandler<FormatCellEventArgs> FormatCell;




        [Category("ObjectListView"),
        Description("This event is triggered when frozeness of the control changes.")]
        public event EventHandler<FreezeEventArgs> Freezing;




        [Category("ObjectListView"),
        Description("This event is triggered when a row needs to be formatted.")]
        public event EventHandler<FormatRowEventArgs> FormatRow;





        [Category("ObjectListView"),
        Description("This event is triggered when a group is about to collapse or expand.")]
        public event EventHandler<GroupExpandingCollapsingEventArgs> GroupExpandingCollapsing;




        [Category("ObjectListView"),
        Description("This event is triggered when a group changes state.")]
        public event EventHandler<GroupStateChangedEventArgs> GroupStateChanged;




        [Category("ObjectListView"),
        Description("This event is triggered when a header checkbox changes value.")]
        public event EventHandler<HeaderCheckBoxChangingEventArgs> HeaderCheckBoxChanging;




        [Category("ObjectListView"),
        Description("This event is triggered when a header needs a tool tip.")]
        public event EventHandler<ToolTipShowingEventArgs> HeaderToolTipShowing;




        [Category("ObjectListView"),
        Description("This event is triggered when the hot item changed.")]
        public event EventHandler<HotItemChangedEventArgs> HotItemChanged;




        [Category("ObjectListView"),
        Description("This event is triggered when a hyperlink cell is clicked.")]
        public event EventHandler<HyperlinkClickedEventArgs> HyperlinkClicked;




        [Category("ObjectListView"),
        Description("This event is triggered when the task text of a group is clicked.")]
        public event EventHandler<GroupTaskClickedEventArgs> GroupTaskClicked;




        [Category("ObjectListView"),
        Description("This event is triggered when the control needs to know if a given cell contains a hyperlink.")]
        public event EventHandler<IsHyperlinkEventArgs> IsHyperlink;




        [Category("ObjectListView"),
        Description("This event is triggered when objects are about to be added to the control")]
        public event EventHandler<ItemsAddingEventArgs> ItemsAdding;




        [Category("ObjectListView"),
        Description("This event is triggered when the contents of the control have changed.")]
        public event EventHandler<ItemsChangedEventArgs> ItemsChanged;







        [Category("ObjectListView"),
        Description("This event is triggered when the contents of the control changes.")]
        public event EventHandler<ItemsChangingEventArgs> ItemsChanging;




        [Category("ObjectListView"),
        Description("This event is triggered when objects are removed from the control.")]
        public event EventHandler<ItemsRemovingEventArgs> ItemsRemoving;











        [Category("ObjectListView"),
        Description("Can the dragged collection of model objects be dropped at the current mouse location")]
        public event EventHandler<ModelDropEventArgs> ModelCanDrop;






        [Category("ObjectListView"),
        Description("A collection of model objects from a ObjectListView has been dropped on this control")]
        public event EventHandler<ModelDropEventArgs> ModelDropped;





        [Category("ObjectListView"),
        Description("This event is triggered once per user action that changes the selection state of one or more rows.")]
        public event EventHandler SelectionChanged;




        [Category("ObjectListView"),
        Description("This event is triggered when the contents of the ObjectListView has scrolled.")]
        public event EventHandler<ScrollEventArgs> Scroll;

        #endregion


        #region OnEvents





        protected virtual void OnAboutToCreateGroups(CreateGroupsEventArgs e) {
            if (AboutToCreateGroups != null)
                AboutToCreateGroups(this, e);
        }





        protected virtual void OnBeforeCreatingGroups(CreateGroupsEventArgs e) {
            if (BeforeCreatingGroups != null)
                BeforeCreatingGroups(this, e);
        }





        protected virtual void OnAfterCreatingGroups(CreateGroupsEventArgs e) {
            if (AfterCreatingGroups != null)
                AfterCreatingGroups(this, e);
        }





        protected virtual void OnAfterSearching(AfterSearchingEventArgs e) {
            if (AfterSearching != null)
                AfterSearching(this, e);
        }





        protected virtual void OnAfterSorting(AfterSortingEventArgs e) {
            if (AfterSorting != null)
                AfterSorting(this, e);
        }





        protected virtual void OnBeforeSearching(BeforeSearchingEventArgs e) {
            if (BeforeSearching != null)
                BeforeSearching(this, e);
        }





        protected virtual void OnBeforeSorting(BeforeSortingEventArgs e) {
            if (BeforeSorting != null)
                BeforeSorting(this, e);
        }





        protected virtual void OnButtonClick(CellClickEventArgs args)
        {
            if (ButtonClick != null)
                ButtonClick(this, args);
        }





        protected virtual void OnCanDrop(OlvDropEventArgs args) {
            if (CanDrop != null)
                CanDrop(this, args);
        }





        protected virtual void OnCellClick(CellClickEventArgs args) {
            if (CellClick != null)
                CellClick(this, args);
        }





        protected virtual void OnCellOver(CellOverEventArgs args) {
            if (CellOver != null)
                CellOver(this, args);
        }





        protected virtual void OnCellRightClick(CellRightClickEventArgs args) {
            if (CellRightClick != null)
                CellRightClick(this, args);
        }





        protected virtual void OnCellToolTip(ToolTipShowingEventArgs args) {
            if (CellToolTipShowing != null)
                CellToolTipShowing(this, args);
        }
        




        protected virtual void OnSubItemChecking(SubItemCheckingEventArgs args) {
            if (SubItemChecking != null)
                SubItemChecking(this, args);
        }





        protected virtual void OnColumnRightClick(ColumnClickEventArgs e) {
            if (ColumnRightClick != null)
                ColumnRightClick(this, e);
        }





        protected virtual void OnDropped(OlvDropEventArgs args) {
            if (Dropped != null)
                Dropped(this, args);
        }





        internal protected virtual void OnFilter(FilterEventArgs e) {
            if (Filter != null)
                Filter(this, e);
        }





        protected virtual void OnFormatCell(FormatCellEventArgs args) {
            if (FormatCell != null)
                FormatCell(this, args);
        }





        protected virtual void OnFormatRow(FormatRowEventArgs args) {
            if (FormatRow != null)
                FormatRow(this, args);
        }





        protected virtual void OnFreezing(FreezeEventArgs args) {
            if (Freezing != null)
                Freezing(this, args);
        }





        protected virtual void OnGroupExpandingCollapsing(GroupExpandingCollapsingEventArgs args)
        {
            if (GroupExpandingCollapsing != null)
                GroupExpandingCollapsing(this, args);
        }





        protected virtual void OnGroupStateChanged(GroupStateChangedEventArgs args)
        {
            if (GroupStateChanged != null)
                GroupStateChanged(this, args);
        }





        protected virtual void OnHeaderCheckBoxChanging(HeaderCheckBoxChangingEventArgs args)
        {
            if (HeaderCheckBoxChanging != null)
                HeaderCheckBoxChanging(this, args);
        }





        protected virtual void OnHeaderToolTip(ToolTipShowingEventArgs args)
        {
            if (HeaderToolTipShowing != null)
                HeaderToolTipShowing(this, args);
        }





        protected virtual void OnHotItemChanged(HotItemChangedEventArgs e) {
            if (HotItemChanged != null)
                HotItemChanged(this, e);
        }





        protected virtual void OnHyperlinkClicked(HyperlinkClickedEventArgs e) {
            if (HyperlinkClicked != null)
                HyperlinkClicked(this, e);
        }





        protected virtual void OnGroupTaskClicked(GroupTaskClickedEventArgs e) {
            if (GroupTaskClicked != null)
                GroupTaskClicked(this, e);
        }





        protected virtual void OnIsHyperlink(IsHyperlinkEventArgs e) {
            if (IsHyperlink != null)
                IsHyperlink(this, e);
        }





        protected virtual void OnItemsAdding(ItemsAddingEventArgs e) {
            if (ItemsAdding != null)
                ItemsAdding(this, e);
        }





        protected virtual void OnItemsChanged(ItemsChangedEventArgs e) {
            if (ItemsChanged != null)
                ItemsChanged(this, e);
        }





        protected virtual void OnItemsChanging(ItemsChangingEventArgs e) {
            if (ItemsChanging != null)
                ItemsChanging(this, e);
        }





        protected virtual void OnItemsRemoving(ItemsRemovingEventArgs e) {
            if (ItemsRemoving != null)
                ItemsRemoving(this, e);
        }





        protected virtual void OnModelCanDrop(ModelDropEventArgs args) {
            if (ModelCanDrop != null)
                ModelCanDrop(this, args);
        }





        protected virtual void OnModelDropped(ModelDropEventArgs args) {
            if (ModelDropped != null)
                ModelDropped(this, args);
        }





        protected virtual void OnSelectionChanged(EventArgs e) {
            if (SelectionChanged != null)
                SelectionChanged(this, e);
        }





        protected virtual void OnScroll(ScrollEventArgs e) {
            if (Scroll != null)
                Scroll(this, e);
        }





        protected virtual void OnCellEditStarting(CellEditEventArgs e) {
            if (CellEditStarting != null)
                CellEditStarting(this, e);
        }




        protected virtual void OnCellEditorValidating(CellEditEventArgs e) {




















            if ((Environment.TickCount - lastValidatingEvent) < 100) {
                e.Cancel = true;
            } else {
                lastValidatingEvent = Environment.TickCount;
                if (CellEditValidating != null)
                    CellEditValidating(this, e);
            }
            lastValidatingEvent = Environment.TickCount;
        }
        private int lastValidatingEvent = 0;




        protected virtual void OnCellEditFinishing(CellEditEventArgs e) {
            if (CellEditFinishing != null)
                CellEditFinishing(this, e);
        }




        protected virtual void OnCellEditFinished(CellEditEventArgs e) {
            if (CellEditFinished != null)
                CellEditFinished(this, e);
        }

        #endregion
    }
    
    public partial class TreeListView
    {

        #region Events




        [Category("ObjectListView"),
        Description("This event is triggered when a branch is about to expand.")]
        public event EventHandler<TreeBranchExpandingEventArgs> Expanding;
 



        [Category("ObjectListView"),
        Description("This event is triggered when a branch is about to collapsed.")]
        public event EventHandler<TreeBranchCollapsingEventArgs> Collapsing;
 



        [Category("ObjectListView"),
        Description("This event is triggered when a branch has been expanded.")]
        public event EventHandler<TreeBranchExpandedEventArgs> Expanded;
 



        [Category("ObjectListView"),
        Description("This event is triggered when a branch has been collapsed.")]
        public event EventHandler<TreeBranchCollapsedEventArgs> Collapsed;
 
        #endregion
 
        #region OnEvents





        protected virtual void OnExpanding(TreeBranchExpandingEventArgs e) {
            if (Expanding != null)
                Expanding(this, e);
        }





        protected virtual void OnCollapsing(TreeBranchCollapsingEventArgs e) {
            if (Collapsing != null)
                Collapsing(this, e);
        }





        protected virtual void OnExpanded(TreeBranchExpandedEventArgs e) {
             if (Expanded != null)
                 Expanded(this, e);
        }





        protected virtual void OnCollapsed(TreeBranchCollapsedEventArgs e) {
            if (Collapsed != null)
                Collapsed(this, e);
        }
 
         #endregion
    }


    #region Event Parameter Blocks




    public class CellEditEventArgs : EventArgs
    {








        public CellEditEventArgs(OLVColumn column, Control control, Rectangle cellBounds, OLVListItem item, int subItemIndex) {
            Control = control;
            this.column = column;
            this.cellBounds = cellBounds;
            listViewItem = item;
            rowObject = item.RowObject;
            this.subItemIndex = subItemIndex;
            value = column.GetValue(item.RowObject);
        }










        public bool Cancel;









        public Control Control;




        public OLVColumn Column {
            get { return column; }
        }
        private OLVColumn column;




        public Object RowObject {
            get { return rowObject; }
        }
        private Object rowObject;




        public OLVListItem ListViewItem {
            get { return listViewItem; }
        }
        private OLVListItem listViewItem;





        public Object NewValue {
            get { return newValue; }
            set { newValue = value; }
        }
        private Object newValue;




        public int SubItemIndex {
            get { return subItemIndex; }
        }
        private int subItemIndex;




        public Object Value {
            get { return value; }
        }
        private Object value;




        public Rectangle CellBounds {
            get { return cellBounds; }
        }
        private Rectangle cellBounds;







        public bool AutoDispose {
            get { return autoDispose; }
            set { autoDispose = value; }
        }
        private bool autoDispose = true;
    }




    public class CancellableEventArgs : EventArgs
    {



        public bool Canceled;
    }




    public class BeforeSortingEventArgs : CancellableEventArgs
    {







        public BeforeSortingEventArgs(OLVColumn column, SortOrder order, OLVColumn column2, SortOrder order2) {
            ColumnToGroupBy = column;
            GroupByOrder = order;
            ColumnToSort = column;
            SortOrder = order;
            SecondaryColumnToSort = column2;
            SecondarySortOrder = order2;
        }










        public BeforeSortingEventArgs(OLVColumn groupColumn, SortOrder groupOrder, OLVColumn column, SortOrder order, OLVColumn column2, SortOrder order2) {
            ColumnToGroupBy = groupColumn;
            GroupByOrder = groupOrder;
            ColumnToSort = column;
            SortOrder = order;
            SecondaryColumnToSort = column2;
            SecondarySortOrder = order2;
        }




        public bool Handled;




        public OLVColumn ColumnToGroupBy;




        public SortOrder GroupByOrder;




        public OLVColumn ColumnToSort;




        public SortOrder SortOrder;




        public OLVColumn SecondaryColumnToSort;




        public SortOrder SecondarySortOrder;
    }




    public class AfterSortingEventArgs : EventArgs
    {









        public AfterSortingEventArgs(OLVColumn groupColumn, SortOrder groupOrder, OLVColumn column, SortOrder order, OLVColumn column2, SortOrder order2) {
            columnToGroupBy = groupColumn;
            groupByOrder = groupOrder;
            columnToSort = column;
            sortOrder = order;
            secondaryColumnToSort = column2;
            secondarySortOrder = order2;
        }





        public AfterSortingEventArgs(BeforeSortingEventArgs args) {
            columnToGroupBy = args.ColumnToGroupBy;
            groupByOrder = args.GroupByOrder;
            columnToSort = args.ColumnToSort;
            sortOrder = args.SortOrder;
            secondaryColumnToSort = args.SecondaryColumnToSort;
            secondarySortOrder = args.SecondarySortOrder;
        }




        public OLVColumn ColumnToGroupBy {
            get { return columnToGroupBy; }
        }
        private OLVColumn columnToGroupBy;




        public SortOrder GroupByOrder {
            get { return groupByOrder; }
        }
        private SortOrder groupByOrder;




        public OLVColumn ColumnToSort {
            get { return columnToSort; }
        }
        private OLVColumn columnToSort;




        public SortOrder SortOrder {
            get { return sortOrder; }
        }
        private SortOrder sortOrder;




        public OLVColumn SecondaryColumnToSort {
            get { return secondaryColumnToSort; }
        }
        private OLVColumn secondaryColumnToSort;




        public SortOrder SecondarySortOrder {
            get { return secondarySortOrder; }
        }
        private SortOrder secondarySortOrder;
    }
    




    public class FilterEventArgs : EventArgs
    {




        public FilterEventArgs(IEnumerable objects) {
            Objects = objects;
        }




        public IEnumerable Objects;




        public IEnumerable FilteredObjects;
    }





    public class ItemsChangedEventArgs : EventArgs
    {



        public ItemsChangedEventArgs() {
        }






        public ItemsChangedEventArgs(int oldObjectCount, int newObjectCount) {
            this.oldObjectCount = oldObjectCount;
            this.newObjectCount = newObjectCount;
        }




        public int OldObjectCount {
            get { return oldObjectCount; }
        }
        private int oldObjectCount;




        public int NewObjectCount {
            get { return newObjectCount; }
        }
        private int newObjectCount;
    }




    public class ItemsAddingEventArgs : CancellableEventArgs
    {




        public ItemsAddingEventArgs(ICollection objectsToAdd)
        {
            ObjectsToAdd = objectsToAdd;
        }
        





        public ItemsAddingEventArgs(int index, ICollection objectsToAdd)
        {
            Index = index;
            ObjectsToAdd = objectsToAdd;
        }




        public int Index;




        public ICollection ObjectsToAdd;
    }







    public class ItemsChangingEventArgs : CancellableEventArgs
    {





        public ItemsChangingEventArgs(IEnumerable oldObjects, IEnumerable newObjects) {
            this.oldObjects = oldObjects;
            NewObjects = newObjects;
        }





        public IEnumerable OldObjects {
            get { return oldObjects; }
        }
        private IEnumerable oldObjects;




        public IEnumerable NewObjects;
    }




    public class ItemsRemovingEventArgs : CancellableEventArgs
    {




        public ItemsRemovingEventArgs(ICollection objectsToRemove) {
            ObjectsToRemove = objectsToRemove;
        }




        public ICollection ObjectsToRemove;
    }




    public class AfterSearchingEventArgs : EventArgs
    {





        public AfterSearchingEventArgs(string stringToFind, int indexSelected) {
            this.stringToFind = stringToFind;
            this.indexSelected = indexSelected;
        }




        public string StringToFind {
            get { return stringToFind; }
        }
        private string stringToFind;




        public bool Handled;





        public int IndexSelected {
            get { return indexSelected; }
        }
        private int indexSelected;
    }




    public class BeforeSearchingEventArgs : CancellableEventArgs
    {





        public BeforeSearchingEventArgs(string stringToFind, int startSearchFrom) {
            StringToFind = stringToFind;
            StartSearchFrom = startSearchFrom;
        }







        public string StringToFind;




        public int StartSearchFrom;
    }




    public class CellEventArgs : EventArgs
    {



        public ObjectListView ListView {
            get { return listView; }
            internal set { listView = value; }
        }
        private ObjectListView listView;





        public object Model {
            get { return model; }
            internal set { model = value; }
        }
        private object model;





        public int RowIndex {
            get { return rowIndex; }
            internal set { rowIndex = value; }
        }
        private int rowIndex = -1;





        public int ColumnIndex {
            get { return columnIndex; }
            internal set { columnIndex = value; }
        }
        private int columnIndex = -1;





        public OLVColumn Column {
            get { return column; }
            internal set { column = value; }
        }
        private OLVColumn column;




        public Point Location {
            get { return location; }
            internal set { location = value; }
        }
        private Point location;




        public Keys ModifierKeys {
            get { return modifierKeys; }
            internal set { modifierKeys = value; }
        }
        private Keys modifierKeys;




        public OLVListItem Item {
            get { return item; }
            internal set { item = value; }
        }
        private OLVListItem item;






        public OLVListSubItem SubItem {
            get { return subItem; }
            internal set { subItem = value; }
        }
        private OLVListSubItem subItem;




        public OlvListViewHitTestInfo HitTest {
            get { return hitTest; }
            internal set { hitTest = value;  }
        }
        private OlvListViewHitTestInfo hitTest;





        public bool Handled;
    }




    public class CellClickEventArgs : CellEventArgs
    {



        public int ClickCount {
            get { return clickCount; }
            set { clickCount = value; }
        }
        private int clickCount;
    }




    public class CellRightClickEventArgs : CellEventArgs
    {





        public ContextMenuStrip MenuStrip;
    }




    public class CellOverEventArgs : CellEventArgs
    {
    }




    public class FreezeEventArgs : EventArgs
    {




        public FreezeEventArgs(int freeze) {
            FreezeLevel = freeze;
        }





        public int FreezeLevel {
            get { return freezeLevel; }
            set { freezeLevel = value; }
        }
        private int freezeLevel;
    }




    public class ToolTipShowingEventArgs : CellEventArgs
    {



        public ToolTipControl ToolTipControl {
            get { return toolTipControl; }
            internal set { toolTipControl = value; }
        }
        private ToolTipControl toolTipControl;





        public string Text;




        public RightToLeft RightToLeft;





        public bool? IsBalloon;





        public Color? BackColor;





        public Color? ForeColor;




        public string Title;




        public ToolTipControl.StandardIcons? StandardIcon;





        public int? AutoPopDelay;




        public Font Font;
    }




    public class HyperlinkEventArgs : EventArgs
    {





        public ObjectListView ListView {
            get { return listView; }
            internal set { listView = value; }
        }
        private ObjectListView listView;




        public object Model {
            get { return model; }
            internal set { model = value; }
        }
        private object model;




        public int RowIndex {
            get { return rowIndex; }
            internal set { rowIndex = value; }
        }
        private int rowIndex = -1;





        public int ColumnIndex {
            get { return columnIndex; }
            internal set { columnIndex = value; }
        }
        private int columnIndex = -1;





        public OLVColumn Column {
            get { return column; }
            internal set { column = value; }
        }
        private OLVColumn column;




        public OLVListItem Item {
            get { return item; }
            internal set { item = value; }
        }
        private OLVListItem item;





        public OLVListSubItem SubItem {
            get { return subItem; }
            internal set { subItem = value; }
        }
        private OLVListSubItem subItem;




        public string Url {
            get { return url; }
            internal set { url = value; }
        }
        private string url;





        public bool Handled
        {
            get { return handled; }
            set { handled = value; }
        }
        private bool handled;
        
    }




    public class IsHyperlinkEventArgs : EventArgs
    {



        public ObjectListView ListView {
            get { return listView; }
            internal set { listView = value; }
        }
        private ObjectListView listView;




        public object Model {
            get { return model; }
            internal set { model = value; }
        }
        private object model;





        public OLVColumn Column {
            get { return column; }
            internal set { column = value; }
        }
        private OLVColumn column;




        public string Text
        {
            get { return text; }
            internal set { text = value; }
        }
        private string text;





        public bool IsHyperlink
        {
            get { return isHyperlink; }
            set { isHyperlink = value; }
        }
        private bool isHyperlink;
        




        public string Url;
    }
    


    public class FormatRowEventArgs : EventArgs
    {





        public ObjectListView ListView {
            get { return listView; }
            internal set { listView = value; }
        }
        private ObjectListView listView;




        public OLVListItem Item {
            get { return item; }
            internal set { item = value; }
        }
        private OLVListItem item;




        public object Model {
            get { return Item.RowObject; }
        }




        public int RowIndex {
            get { return rowIndex; }
            internal set { rowIndex = value; }
        }
        private int rowIndex = -1;




        public int DisplayIndex {
            get { return displayIndex; }
            internal set { displayIndex = value; }
        }   
        private int displayIndex = -1;




        public bool UseCellFormatEvents
        {
            get { return useCellFormatEvents; }
            set { useCellFormatEvents = value; }
        }
        private bool useCellFormatEvents;
    }




    public class FormatCellEventArgs : FormatRowEventArgs
    {




        public int ColumnIndex {
            get { return columnIndex; }
            internal set { columnIndex = value; }
        }
        private int columnIndex = -1;





        public OLVColumn Column {
            get { return column; }
            internal set { column = value; }
        }
        private OLVColumn column;





        public OLVListSubItem SubItem {
            get { return subItem; }
            internal set { subItem = value; }
        }
        private OLVListSubItem subItem;





        public object CellValue {
            get { return SubItem == null ? null : SubItem.ModelValue; }
        }
    }




    public class HyperlinkClickedEventArgs : CellEventArgs
    {



        public string Url
        {
            get { return url; }
            set { url = value; }
        }
        private string url;
        
    }




    public class HeaderCheckBoxChangingEventArgs : CancelEventArgs {




        public OLVColumn Column {
            get { return column; }
            internal set { column = value; }
        }
        private OLVColumn column;




        public CheckState NewCheckState {
            get { return newCheckState; }
            set { newCheckState = value; }
        }
        private CheckState newCheckState;
    }




    public class HotItemChangedEventArgs : EventArgs
    {




        public bool Handled
        {
            get { return handled; }
            set { handled = value; }
        }
        private bool handled;
            



        public HitTestLocation HotCellHitLocation {
            get { return newHotCellHitLocation; }
            internal set { newHotCellHitLocation = value; }
        }
        private HitTestLocation newHotCellHitLocation;




        public virtual HitTestLocationEx HotCellHitLocationEx
        {
            get { return hotCellHitLocationEx; }
            internal set { hotCellHitLocationEx = value; }
        }
        private HitTestLocationEx hotCellHitLocationEx;





        public int HotColumnIndex {
            get { return newHotColumnIndex; }
            internal set { newHotColumnIndex = value; }
        }
        private int newHotColumnIndex;




        public int HotRowIndex {
            get { return newHotRowIndex; }
            internal set { newHotRowIndex = value; }
        }
        private int newHotRowIndex;




        public OLVGroup HotGroup
        {
            get { return hotGroup; }
            internal set { hotGroup = value; }
        }
        private OLVGroup hotGroup;




        public HitTestLocation OldHotCellHitLocation {
            get { return oldHotCellHitLocation; }
            internal set { oldHotCellHitLocation = value; }
        }
        private HitTestLocation oldHotCellHitLocation;




        public virtual HitTestLocationEx OldHotCellHitLocationEx
        {
            get { return oldHotCellHitLocationEx; }
            internal set { oldHotCellHitLocationEx = value; }
        }
        private HitTestLocationEx oldHotCellHitLocationEx;




        public int OldHotColumnIndex {
            get { return oldHotColumnIndex; }
            internal set { oldHotColumnIndex = value; }
        }
        private int oldHotColumnIndex;




        public int OldHotRowIndex {
            get { return oldHotRowIndex; }
            internal set { oldHotRowIndex = value; }
        }
        private int oldHotRowIndex;




        public OLVGroup OldHotGroup
        {
            get { return oldHotGroup; }
            internal set { oldHotGroup = value; }
        }
        private OLVGroup oldHotGroup;








        public override string ToString() {
            return string.Format("NewHotCellHitLocation: {0}, HotCellHitLocationEx: {1}, NewHotColumnIndex: {2}, NewHotRowIndex: {3}, HotGroup: {4}", newHotCellHitLocation, hotCellHitLocationEx, newHotColumnIndex, newHotRowIndex, hotGroup);
        }
    }
    



    public class SubItemCheckingEventArgs : CancellableEventArgs
    {








        public SubItemCheckingEventArgs(OLVColumn column, OLVListItem item, int subItemIndex, CheckState currentValue, CheckState newValue) {
            this.column = column;
            listViewItem = item;
            this.subItemIndex = subItemIndex;
            this.currentValue = currentValue;
            this.newValue = newValue;
        }




        public OLVColumn Column {
            get { return column; }
        }
        private OLVColumn column;




        public Object RowObject {
            get { return listViewItem.RowObject; }
        }




        public OLVListItem ListViewItem {
            get { return listViewItem; }
        }
        private OLVListItem listViewItem;




        public CheckState CurrentValue {
            get { return currentValue; }
        }
        private CheckState currentValue;




        public CheckState NewValue {
            get { return newValue; }
            set { newValue = value; }
        }
        private CheckState newValue;




        public int SubItemIndex {
            get { return subItemIndex; }
        }
        private int subItemIndex;
    }




    public class CreateGroupsEventArgs : EventArgs
    {




        public CreateGroupsEventArgs(GroupingParameters parms) {
            parameters = parms;
        }




        public GroupingParameters Parameters {
            get { return parameters; }
        }
        private GroupingParameters parameters;




        public IList<OLVGroup> Groups {
            get { return groups; }
            set { groups = value; }
        }
        private IList<OLVGroup> groups;




        public bool Canceled
        {
            get { return canceled; }
            set { canceled = value; }
        }
        private bool canceled;
        
    }




    public class GroupTaskClickedEventArgs : EventArgs
    {




        public GroupTaskClickedEventArgs(OLVGroup group)
        {
            this.group = group;
        }




        public OLVGroup Group
        {
            get { return group; }
        }
        private readonly OLVGroup group;
    }




    public class GroupExpandingCollapsingEventArgs : CancellableEventArgs
    {




        public GroupExpandingCollapsingEventArgs(OLVGroup group) {
            olvGroup = @group ?? throw new ArgumentNullException("group");
        }




        public OLVGroup Group
        {
            get { return olvGroup; }
        }
        private readonly OLVGroup olvGroup;





        public bool IsExpanding {
            get { return Group.Collapsed; }
        }
    }




    public class GroupStateChangedEventArgs : EventArgs {






        public GroupStateChangedEventArgs(OLVGroup group, GroupState oldState, GroupState newState) {
            this.group = group;
            this.oldState = oldState;
            this.newState = newState;
        }




        public bool Collapsed {
            get {
                return ((oldState & GroupState.LVGS_COLLAPSED) != GroupState.LVGS_COLLAPSED) &&
                       ((newState & GroupState.LVGS_COLLAPSED) == GroupState.LVGS_COLLAPSED);
            }
        }




        public bool Focused {
            get {
                return ((oldState & GroupState.LVGS_FOCUSED) != GroupState.LVGS_FOCUSED) &&
                       ((newState & GroupState.LVGS_FOCUSED) == GroupState.LVGS_FOCUSED);
            }
        }




        public bool Selected {
            get {
                return ((oldState & GroupState.LVGS_SELECTED) != GroupState.LVGS_SELECTED) &&
                       ((newState & GroupState.LVGS_SELECTED) == GroupState.LVGS_SELECTED);
            }
        }




        public bool Uncollapsed {
            get {
                return ((oldState & GroupState.LVGS_COLLAPSED) == GroupState.LVGS_COLLAPSED) &&
                       ((newState & GroupState.LVGS_COLLAPSED) != GroupState.LVGS_COLLAPSED);
            }
        }




        public bool Unfocused
        {
            get
            {
                return ((oldState & GroupState.LVGS_FOCUSED) == GroupState.LVGS_FOCUSED) &&
                       ((newState & GroupState.LVGS_FOCUSED) != GroupState.LVGS_FOCUSED);
            }
        }




        public bool Unselected
        {
            get
            {
                return ((oldState & GroupState.LVGS_SELECTED) == GroupState.LVGS_SELECTED) &&
                       ((newState & GroupState.LVGS_SELECTED) != GroupState.LVGS_SELECTED);
            }
        }




        public OLVGroup Group {
            get { return group; }
        }

        private readonly OLVGroup group;




        public GroupState OldState {
            get { return oldState; }
        }

        private readonly GroupState oldState;





        public GroupState NewState {
            get { return newState; }
        }

        private readonly GroupState newState;
    }




    public class TreeBranchExpandingEventArgs : CancellableEventArgs
    {





        public TreeBranchExpandingEventArgs(object model, OLVListItem item)
        {
            Model = model;
            Item = item;
        }




        public object Model
        {
            get { return model; }
            private set { model = value; }
        }
        private object model;




        public OLVListItem Item
        {
            get { return item; }
            private set { item = value; }
        }
        private OLVListItem item;

    }




    public class TreeBranchExpandedEventArgs : EventArgs
    {





        public TreeBranchExpandedEventArgs(object model, OLVListItem item)
        {
            Model = model;
            Item = item;
        }




        public object Model
        {
            get { return model; }
            private set { model = value; }
        }
        private object model;




        public OLVListItem Item
        {
            get { return item; }
            private set { item = value; }
        }
        private OLVListItem item;

    }




    public class TreeBranchCollapsingEventArgs : CancellableEventArgs
    {





        public TreeBranchCollapsingEventArgs(object model, OLVListItem item)
        {
            Model = model;
            Item = item;
        }




        public object Model
        {
            get { return model; }
            private set { model = value; }
        }
        private object model;




        public OLVListItem Item
        {
            get { return item; }
            private set { item = value; }
        }
        private OLVListItem item;
    }





    public class TreeBranchCollapsedEventArgs : EventArgs
    {





        public TreeBranchCollapsedEventArgs(object model, OLVListItem item)
        {
            Model = model;
            Item = item;
        }




        public object Model
        {
            get { return model; }
            private set { model = value; }
        }
        private object model;




        public OLVListItem Item
        {
            get { return item; }
            private set { item = value; }
        }
        private OLVListItem item;

    }

    #endregion


}
