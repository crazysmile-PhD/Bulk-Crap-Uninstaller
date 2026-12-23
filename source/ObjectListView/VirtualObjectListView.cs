/*
 * VirtualObjectListView - A virtual listview delays fetching model objects until they are actually displayed.
 *
 * Author: Phillip Piper
 * Date: 27/09/2008 9:15 AM
 *
 * Change log:
 * 2015-06-14   JPP  - Moved handling of CheckBoxes on virtual lists into base class (ObjectListView).
 *                     This allows the property to be set correctly, even when set via an upcast reference.
 * 2015-03-25   JPP  - Subscribe to change notifications when objects are added
 * v2.8
 * 2014-09-26   JPP  - Correct an incorrect use of checkStateMap when setting CheckedObjects
 *                     and a CheckStateGetter is installed
 * v2.6
 * 2012-06-13   JPP  - Corrected several bugs related to groups on virtual lists.
 *                   - Added EnsureNthGroupVisible() since EnsureGroupVisible() can't work on virtual lists.
 * v2.5.1
 * 2012-05-04   JPP  - Avoid bug/feature in ListView.VirtalListSize setter that causes flickering
 *                     when the size of the list changes.
 * 2012-04-24   JPP  - Fixed bug that occurred when adding/removing item while the view was grouped.
 * v2.5
 * 2011-05-31   JPP  - Setting CheckedObjects is more efficient on large collections
 * 2011-04-05   JPP  - CheckedObjects now only returns objects that are currently in the list.
 *                     ClearObjects() now resets all check state info.
 * 2011-03-31   JPP  - Filtering on grouped virtual lists no longer behaves strangely.
 * 2011-03-17   JPP  - Virtual lists can (finally) set CheckBoxes back to false if it has been set to true.
 *                     (this is a little hacky and may not work reliably).
 *                   - GetNextItem() and GetPreviousItem() now work on grouped virtual lists.
 * 2011-03-08   JPP  - BREAKING CHANGE: 'DataSource' was renamed to 'VirtualListDataSource'. This was necessary
 *                     to allow FastDataListView which is both a DataListView AND a VirtualListView --
 *                     which both used a 'DataSource' property :(
 * v2.4
 * 2010-04-01   JPP  - Support filtering
 * v2.3
 * 2009-08-28   JPP  - BIG CHANGE. Virtual lists can now have groups!
 *                   - Objects property now uses "yield return" -- much more efficient for big lists
 * 2009-08-07   JPP  - Use new scheme for formatting rows/cells
 * v2.2.1
 * 2009-07-24   JPP  - Added specialised version of RefreshSelectedObjects() which works efficiently with virtual lists
 *                     (thanks to chriss85 for finding this bug)
 * 2009-07-03   JPP  - Standardized code format
 * v2.2
 * 2009-04-06   JPP  - ClearObjects() now works again
 * v2.1
 * 2009-02-24   JPP  - Removed redundant OnMouseDown() since checkbox
 *                     handling is now handled in the base class
 * 2009-01-07   JPP  - Made all public and protected methods virtual 
 * 2008-12-07   JPP  - Trigger Before/AfterSearching events
 * 2008-11-15   JPP  - Fixed some caching issues
 * 2008-11-05   JPP  - Rewrote handling of check boxes
 * 2008-10-28   JPP  - Handle SetSelectedObjects(null)
 * 2008-10-02   JPP  - MAJOR CHANGE: Use IVirtualListDataSource
 * 2008-09-27   JPP  - Separated from ObjectListView.cs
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
using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using MethodInvoker = System.Windows.Forms.MethodInvoker;

namespace BrightIdeasSoftware
{






















    public class VirtualObjectListView : ObjectListView
    {



        public VirtualObjectListView()
            : base() {
            VirtualMode = true;

            CacheVirtualItems += new CacheVirtualItemsEventHandler(HandleCacheVirtualItems);
            RetrieveVirtualItem += new RetrieveVirtualItemEventHandler(HandleRetrieveVirtualItem);
            SearchForVirtualItem += new SearchForVirtualItemEventHandler(HandleSearchForVirtualItem);




            VirtualListDataSource = new VirtualListVersion1DataSource(this);



            PersistentCheckBoxes = true;
        }

        #region Public Properties




        [Browsable(false)]
        public override bool CanShowGroups {
            get {

                return (IsVistaOrLater && GroupingStrategy != null);
            }
        }




























        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public override IList CheckedObjects {
            get {

                if (!CheckBoxes)
                    return new ArrayList();


                if (VirtualListDataSource == null)
                    return new ArrayList();



                if (CheckStateGetter != null)
                    return base.CheckedObjects;


                ArrayList objects = new ArrayList();
                foreach (KeyValuePair<Object, CheckState> kvp in CheckStateMap)
                {
                    if (kvp.Value == CheckState.Checked && 
                        (!CheckedObjectsMustStillExistInList ||
                         VirtualListDataSource.GetObjectIndex(kvp.Key) >= 0))
                        objects.Add(kvp.Key);
                }
                return objects;
            }
            set {
                if (!CheckBoxes)
                    return;



                if (CheckStateGetter != null) {
                    base.CheckedObjects = value;
                    return;
                }

                Stopwatch sw = Stopwatch.StartNew();


                Hashtable table = new Hashtable(GetItemCount());
                if (value != null) {
                    foreach (object x in value)
                        table[x] = true;
                }

                BeginUpdate();


                Object[] keys = new Object[CheckStateMap.Count];
                CheckStateMap.Keys.CopyTo(keys, 0);
                foreach (Object key in keys) {
                    if (!table.Contains(key))
                        SetObjectCheckedness(key, CheckState.Unchecked);
                }


                foreach (Object x in table.Keys)
                    SetObjectCheckedness(x, CheckState.Checked);

                EndUpdate();

                Debug.WriteLine(String.Format("PERF - Setting virtual CheckedObjects on {2} objects took {0}ms / {1} ticks", sw.ElapsedMilliseconds, sw.ElapsedTicks, GetItemCount()));
            }
        }








        [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
        protected internal bool CheckedObjectsMustStillExistInList
        {
            get { return checkedObjectsMustStillExistInList; }
            set { checkedObjectsMustStillExistInList = value; }
        }
        private bool checkedObjectsMustStillExistInList = true;




        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public override IEnumerable FilteredObjects {
            get {
                for (int i = 0; i < GetItemCount(); i++)
                    yield return GetModelObject(i);
            }
        }







        [Browsable(false),
        DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public IVirtualGroups GroupingStrategy {
            get { return groupingStrategy; }
            set { groupingStrategy = value; }
        }
        private IVirtualGroups groupingStrategy;







        public override bool IsFiltering {
            get {
                return base.IsFiltering && (VirtualListDataSource is IFilterableDataSource);
            }
        }















        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public override IEnumerable Objects {
            get {
                IFilterableDataSource filterable = VirtualListDataSource as IFilterableDataSource;
                try {


                    if (filterable != null && UseFiltering)
                        filterable.ApplyFilters(null, null);
                    return FilteredObjects;
                } finally {
                    if (filterable != null && UseFiltering)
                        filterable.ApplyFilters(ModelFilter, ListFilter);
                }
            }
            set { base.Objects = value; }
        }





        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual RowGetterDelegate RowGetter {
            get { return ((VirtualListVersion1DataSource)virtualListDataSource).RowGetter; }
            set { ((VirtualListVersion1DataSource)virtualListDataSource).RowGetter = value; }
        }




        [Category("Appearance"),
         Description("Should the list view show items in groups?"),
         DefaultValue(true)]
        override public bool ShowGroups {
            get {

                return IsVistaOrLater && showGroups;
            }
            set {
                showGroups = value;
                if (Created && !value) 
                    DisableVirtualGroups();
            }
        }
        private bool showGroups;






        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual IVirtualListDataSource VirtualListDataSource {
            get {
                return virtualListDataSource;
            }
            set {
                virtualListDataSource = value;
                CustomSorter = delegate(OLVColumn column, SortOrder sortOrder) {
                    ClearCachedInfo();
                    virtualListDataSource.Sort(column, sortOrder);
                };
                BuildList(false);
            }
        }
        private IVirtualListDataSource virtualListDataSource;











        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        protected new virtual int VirtualListSize {
            get { return base.VirtualListSize; }
            set {
                if (value == VirtualListSize || value < 0)
                    return;


                if (virtualListSizeFieldInfo == null) {
                    virtualListSizeFieldInfo = typeof(ListView).GetField("virtualListSize", BindingFlags.NonPublic | BindingFlags.Instance);
                    Debug.Assert(virtualListSizeFieldInfo != null);
                }


                virtualListSizeFieldInfo.SetValue(this, value);


                if (IsHandleCreated && !DesignMode)
                    NativeMethods.SetItemCount(this, value);
            }
        }
        static private FieldInfo virtualListSizeFieldInfo;

        #endregion

        #region OLV accessing





        public override int GetItemCount() {
            return VirtualListSize;
        }






        public override object GetModelObject(int index) {
            if (VirtualListDataSource != null && index >= 0 && index < GetItemCount())
                return VirtualListDataSource.GetNthObject(index);
            else
                return null;
        }






        public override int IndexOf(Object modelObject) {
            if (VirtualListDataSource == null || modelObject == null)
                return -1;

            return VirtualListDataSource.GetObjectIndex(modelObject);
        }







        public override OLVListItem ModelToItem(object modelObject) {
            if (VirtualListDataSource == null || modelObject == null)
                return null;

            int index = VirtualListDataSource.GetObjectIndex(modelObject);
            return index >= 0 ? GetItem(index) : null;
        }

        #endregion

        #region Object manipulation











        public override void AddObjects(ICollection modelObjects) {
            if (VirtualListDataSource == null)
                return;


            ItemsAddingEventArgs args = new ItemsAddingEventArgs(modelObjects);
            OnItemsAdding(args);
            if (args.Canceled)
                return;

            try
            {
                BeginUpdate();
                VirtualListDataSource.AddObjects(args.ObjectsToAdd);
                BuildList();
                SubscribeNotifications(args.ObjectsToAdd);
            }
            finally
            {
                EndUpdate();
            }
        }





        public override void ClearObjects() {
            if (InvokeRequired)
                Invoke(new MethodInvoker(ClearObjects));
            else {
                CheckStateMap.Clear();
                SetObjects(new ArrayList());
            }
        }











        public virtual void EnsureNthGroupVisible(int groupIndex) {
            if (!ShowGroups)
                return;

            if (groupIndex <= 0 || groupIndex >= OLVGroups.Count) {

                int delta = 0 - NativeMethods.GetScrollPosition(this, false);
                NativeMethods.Scroll(this, 0, delta);
            } else {

                OLVGroup previousGroup = OLVGroups[groupIndex - 1];
                int lastItemInGroup = GroupingStrategy.GetGroupMember(previousGroup, previousGroup.VirtualItemCount - 1);
                Rectangle r = GetItemRect(lastItemInGroup);



                int delta = r.Y + r.Height / 2;
                NativeMethods.Scroll(this, 0, delta);
            }
        }











        public override void InsertObjects(int index, ICollection modelObjects)
        {
            if (VirtualListDataSource == null)
                return;


            ItemsAddingEventArgs args = new ItemsAddingEventArgs(index, modelObjects);
            OnItemsAdding(args);
            if (args.Canceled)
                return;

            try
            {
                BeginUpdate();
                VirtualListDataSource.InsertObjects(index, args.ObjectsToAdd);
                BuildList();
                SubscribeNotifications(args.ObjectsToAdd);
            }
            finally
            {
                EndUpdate();
            }
        }





        public override void RefreshObjects(IList modelObjects) {
            if (InvokeRequired) {
                Invoke(new MethodInvoker(() => RefreshObjects(modelObjects)));
                return;
            }


            if (VirtualListDataSource == null)
                return;

            try {
                BeginUpdate();
                ClearCachedInfo();
                foreach (object modelObject in modelObjects) {
                    int index = VirtualListDataSource.GetObjectIndex(modelObject);
                    if (index >= 0) {
                        VirtualListDataSource.UpdateObject(index, modelObject);
                        RedrawItems(index, index, true);
                    }
                }
            }
            finally {
                EndUpdate();
            }
        }





        public override void RefreshSelectedObjects() {
            foreach (int index in SelectedIndices)
                RedrawItems(index, index, true);
        }













        public override void RemoveObjects(ICollection modelObjects) {
            if (VirtualListDataSource == null)
                return;


            ItemsRemovingEventArgs args = new ItemsRemovingEventArgs(modelObjects);
            OnItemsRemoving(args);
            if (args.Canceled)
                return;

            try {
                BeginUpdate();
                VirtualListDataSource.RemoveObjects(args.ObjectsToRemove);
                BuildList();
                UnsubscribeNotifications(args.ObjectsToRemove);
            }
            finally {
                EndUpdate();
            }
        }






        public override void SelectObject(object modelObject, bool setFocus) {

            if (VirtualListDataSource == null)
                return;


            int index = VirtualListDataSource.GetObjectIndex(modelObject);
            if (index < 0 || index >= VirtualListSize)
                return;


            if (SelectedIndices.Count == 1 && SelectedIndices[0] == index)
                return;


            SelectedIndices.Clear();
            SelectedIndices.Add(index);
            if (setFocus && SelectedItem != null)
                SelectedItem.Focused = true;
        }







        public override void SelectObjects(IList modelObjects) {

            if (VirtualListDataSource == null)
                return;

            SelectedIndices.Clear();

            if (modelObjects == null)
                return;

            foreach (object modelObject in modelObjects) {
                int index = VirtualListDataSource.GetObjectIndex(modelObject);
                if (index >= 0 && index < VirtualListSize)
                    SelectedIndices.Add(index);
            }
        }






        public override void SetObjects(IEnumerable collection, bool preserveState) {
            if (InvokeRequired) {
                Invoke((MethodInvoker)delegate { SetObjects(collection, preserveState); });
                return;
            }

            if (VirtualListDataSource == null)
                return;


            ItemsChangingEventArgs args = new ItemsChangingEventArgs(null, collection);
            OnItemsChanging(args);
            if (args.Canceled)
                return;

            BeginUpdate();
            try {
                VirtualListDataSource.SetObjects(args.NewObjects);
                BuildList();
                UpdateNotificationSubscriptions(args.NewObjects);
            }
            finally {
                EndUpdate();
            }
        }

        #endregion

        #region Check boxes


















































        protected override CheckState? GetCheckState(object modelObject)
        {
            if (CheckStateGetter != null)
                return base.GetCheckState(modelObject);

            CheckState state;
            if (modelObject != null && CheckStateMap.TryGetValue(modelObject, out state))
                return state;
            return CheckState.Unchecked;
        }

        #endregion

        #region Implementation







        public override void BuildList(bool shouldPreserveSelection) {
            UpdateVirtualListSize();
            ClearCachedInfo();
            if (ShowGroups)
                BuildGroups();
            else
                Sort();
            Invalidate();
        }




        public override void ClearCachedInfo() {
            lastRetrieveVirtualItemIndex = -1;
        }





        protected override void CreateGroups(IEnumerable<OLVGroup> groups) {




            NativeMethods.ClearGroups(this);

            EnableVirtualGroups();

            foreach (OLVGroup group in groups) {
                Debug.Assert(group.Items.Count == 0, "Groups in virtual lists cannot set Items. Use VirtualItemCount instead.");
                Debug.Assert(group.VirtualItemCount > 0, "VirtualItemCount must be greater than 0.");

                group.InsertGroupNewStyle(this);
            }
        }




        protected void DisableVirtualGroups() {
            NativeMethods.ClearGroups(this);


            const int LVM_ENABLEGROUPVIEW = 0x1000 + 157;
            IntPtr x = NativeMethods.SendMessage(Handle, LVM_ENABLEGROUPVIEW, 0, 0);


            const int LVM_SETOWNERDATACALLBACK = 0x10BB;
            IntPtr x2 = NativeMethods.SendMessage(Handle, LVM_SETOWNERDATACALLBACK, 0, 0);

        }




        protected void EnableVirtualGroups() {


            if (ownerDataCallbackImpl == null)
                ownerDataCallbackImpl = new OwnerDataCallbackImpl(this);

            const int LVM_SETOWNERDATACALLBACK = 0x10BB;
            IntPtr ptr = Marshal.GetComInterfaceForObject(ownerDataCallbackImpl, typeof(IOwnerDataCallback));
            IntPtr x = NativeMethods.SendMessage(Handle, LVM_SETOWNERDATACALLBACK, ptr, 0);

            Marshal.Release(ptr);

            const int LVM_ENABLEGROUPVIEW = 0x1000 + 157;
            x = NativeMethods.SendMessage(Handle, LVM_ENABLEGROUPVIEW, 1, 0);

        }
        private OwnerDataCallbackImpl ownerDataCallbackImpl;








        public override int GetDisplayOrderOfItemIndex(int itemIndex) {
            if (!ShowGroups)
                return itemIndex;

            int groupIndex = GroupingStrategy.GetGroup(itemIndex);
            int displayIndex = 0;
            for (int i = 0; i < groupIndex - 1; i++)
                displayIndex += OLVGroups[i].VirtualItemCount;
            displayIndex += GroupingStrategy.GetIndexWithinGroup(OLVGroups[groupIndex], itemIndex);

            return displayIndex;
        }







        public override OLVListItem GetLastItemInDisplayOrder() {
            if (!ShowGroups)
                return base.GetLastItemInDisplayOrder();

            if (OLVGroups.Count > 0) {
                OLVGroup lastGroup = OLVGroups[OLVGroups.Count - 1];
                if (lastGroup.VirtualItemCount > 0)
                    return GetItem(GroupingStrategy.GetGroupMember(lastGroup, lastGroup.VirtualItemCount - 1));
            }

            return null;
        }








        public override OLVListItem GetNthItemInDisplayOrder(int n) {
            if (!ShowGroups || OLVGroups == null || OLVGroups.Count == 0)
                return GetItem(n);

            foreach (OLVGroup group in OLVGroups) {
                if (n < group.VirtualItemCount)
                    return GetItem(GroupingStrategy.GetGroupMember(group, n));

                n -= group.VirtualItemCount;
            }

            return null;
        }








        public override OLVListItem GetNextItem(OLVListItem itemToFind) {
            if (!ShowGroups) 
                return base.GetNextItem(itemToFind);


            if (OLVGroups == null || OLVGroups.Count == 0)
                return null;


            if (itemToFind == null) {
                return GetItem(GroupingStrategy.GetGroupMember(OLVGroups[0], 0));
            }


            int groupIndex = GroupingStrategy.GetGroup(itemToFind.Index);
            int indexWithinGroup = GroupingStrategy.GetIndexWithinGroup(OLVGroups[groupIndex], itemToFind.Index);


            if (indexWithinGroup < OLVGroups[groupIndex].VirtualItemCount - 1)
                return GetItem(GroupingStrategy.GetGroupMember(OLVGroups[groupIndex], indexWithinGroup + 1));
            


            if (groupIndex < OLVGroups.Count - 1)
                return GetItem(GroupingStrategy.GetGroupMember(OLVGroups[groupIndex + 1], 0));

            return null;
        }








        public override OLVListItem GetPreviousItem(OLVListItem itemToFind) {
            if (!ShowGroups) 
                return base.GetPreviousItem(itemToFind);


            if (OLVGroups == null || OLVGroups.Count == 0)
                return null;


            if (itemToFind == null) {
                OLVGroup lastGroup = OLVGroups[OLVGroups.Count - 1];
                return GetItem(GroupingStrategy.GetGroupMember(lastGroup, lastGroup.VirtualItemCount - 1));
            }


            int groupIndex = GroupingStrategy.GetGroup(itemToFind.Index);
            int indexWithinGroup = GroupingStrategy.GetIndexWithinGroup(OLVGroups[groupIndex], itemToFind.Index);


            if (indexWithinGroup > 0)
                return GetItem(GroupingStrategy.GetGroupMember(OLVGroups[groupIndex], indexWithinGroup - 1));



            if (groupIndex > 0) {
                OLVGroup previousGroup = OLVGroups[groupIndex - 1];
                return GetItem(GroupingStrategy.GetGroupMember(previousGroup, previousGroup.VirtualItemCount - 1));
            }

            return null;
        }






        protected override IList<OLVGroup> MakeGroups(GroupingParameters parms) {
            if (GroupingStrategy == null)
                return new List<OLVGroup>();
            else
                return GroupingStrategy.GetGroups(parms);
        }






        public virtual OLVListItem MakeListViewItem(int itemIndex) {
            OLVListItem olvi = new OLVListItem(GetModelObject(itemIndex));
            FillInValues(olvi, olvi.RowObject);

            PostProcessOneRow(itemIndex, GetDisplayOrderOfItemIndex(itemIndex), olvi);

            if (HotRowIndex == itemIndex)
                UpdateHotRow(olvi);

            return olvi;
        }




        protected override void PostProcessRows() {
        }









        protected override CheckState PutCheckState(object modelObject, CheckState state) {
            state = base.PutCheckState(modelObject, state);
            CheckStateMap[modelObject] = state;
            return state;
        }





        public override void RefreshItem(OLVListItem olvi) {
            ClearCachedInfo();
            RedrawItems(olvi.Index, olvi.Index, true);
        }





        protected virtual void SetVirtualListSize(int newSize) {
            if (newSize < 0 || VirtualListSize == newSize)
                return;

            int oldSize = VirtualListSize;

            ClearCachedInfo();






            try {
                if (newSize == 0 && TopItemIndex > 0)
                    TopItemIndex = 0;
            }
            catch (Exception) {

            }


            try {
                VirtualListSize = newSize;
            }
            catch (ArgumentOutOfRangeException) {

            }
            catch (NullReferenceException) {

            }


            OnItemsChanged(new ItemsChangedEventArgs(oldSize, VirtualListSize));
        }














        protected override void TakeOwnershipOfObjects() {
        }




        protected override void UpdateFiltering() {
            if (VirtualListDataSource is not IFilterableDataSource filterable)
                return;

            BeginUpdate();
            try {
                int originalSize = VirtualListSize;
                filterable.ApplyFilters(ModelFilter, ListFilter);
                BuildList();




            }
            finally {
                EndUpdate();
            }
        }




        public virtual void UpdateVirtualListSize() {
            if (VirtualListDataSource != null)
                SetVirtualListSize(VirtualListDataSource.GetObjectCount());
        }

        #endregion

        #region Event handlers






        protected virtual void HandleCacheVirtualItems(object sender, CacheVirtualItemsEventArgs e) {
            if (VirtualListDataSource != null)
                VirtualListDataSource.PrepareCache(e.StartIndex, e.EndIndex);
        }






        protected virtual void HandleRetrieveVirtualItem(object sender, RetrieveVirtualItemEventArgs e) {





            if (lastRetrieveVirtualItemIndex != e.ItemIndex) {
                lastRetrieveVirtualItemIndex = e.ItemIndex;
                lastRetrieveVirtualItem = MakeListViewItem(e.ItemIndex);
            }
            e.Item = lastRetrieveVirtualItem;
        }






        protected virtual void HandleSearchForVirtualItem(object sender, SearchForVirtualItemEventArgs e) {




            if (VirtualListDataSource == null)
                return;



            int start = Math.Min(e.StartIndex, VirtualListDataSource.GetObjectCount() - 1);


            BeforeSearchingEventArgs args = new BeforeSearchingEventArgs(e.Text, start);
            OnBeforeSearching(args);
            if (args.Canceled)
                return;


            int i = FindMatchingRow(args.StringToFind, args.StartSearchFrom, e.Direction);


            AfterSearchingEventArgs args2 = new AfterSearchingEventArgs(args.StringToFind, i);
            OnAfterSearching(args2);


            if (i != -1)
                e.Index = i;
        }









        protected override int FindMatchInRange(string text, int first, int last, OLVColumn column) {
            return VirtualListDataSource.SearchText(text, first, last, column);
        }

        #endregion

        #region Variable declaractions

        private OLVListItem lastRetrieveVirtualItem;
        private int lastRetrieveVirtualItemIndex = -1;

        #endregion
    }
}
