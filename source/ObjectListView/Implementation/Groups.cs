/*
 * Groups - Enhancements to the normal ListViewGroup
 *
 * Author: Phillip Piper
 * Date: 22/08/2009 6:03PM
 *
 * Change log:
 * v2.3
 * 2009-09-09   JPP  - Added Collapsed and Collapsible properties
 * 2009-09-01   JPP  - Cleaned up code, added more docs
 *                   - Works under VS2005 again
 * 2009-08-22   JPP  - Initial version
 *
 * To do:
 * - Implement subseting
 * - Implement footer items
 * 
 * Copyright (C) 2009-2014 Phillip Piper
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
using System.Reflection;
using System.Windows.Forms;
using System.Runtime.InteropServices;

namespace BrightIdeasSoftware
{




    [Flags]
    public enum GroupState
    {



        LVGS_NORMAL = 0x0,




        LVGS_COLLAPSED = 0x1,




        LVGS_HIDDEN = 0x2,




        LVGS_NOHEADER = 0x4,




        LVGS_COLLAPSIBLE = 0x8,




        LVGS_FOCUSED = 0x10,




        LVGS_SELECTED = 0x20,




        LVGS_SUBSETED = 0x40,




        LVGS_SUBSETLINKFOCUSED = 0x80,




        LVGS_ALL = 0xFFFF
    }





    [Flags]
    public enum GroupMask
    {



        LVGF_NONE = 0,




        LVGF_HEADER = 1,




        LVGF_FOOTER = 2,




        LVGF_STATE = 4,




        LVGF_ALIGN = 8,




        LVGF_GROUPID = 0x10,




        LVGF_SUBTITLE = 0x00100,  




        LVGF_TASK = 0x00200, 




        LVGF_DESCRIPTIONTOP = 0x00400,  




        LVGF_DESCRIPTIONBOTTOM = 0x00800,  




        LVGF_TITLEIMAGE = 0x01000,  




        LVGF_EXTENDEDIMAGE = 0x02000,  
        



        LVGF_ITEMS = 0x04000,  
        



        LVGF_SUBSET = 0x08000,  
     



        LVGF_SUBSETITEMS = 0x10000  
    }




    [Flags]
    public enum GroupMetricsMask
    {



        LVGMF_NONE = 0,




        LVGMF_BORDERSIZE = 1,




        LVGMF_BORDERCOLOR = 2,




        LVGMF_TEXTCOLOR = 4
    }


















    public class OLVGroup
    {
        #region Creation




        public OLVGroup() : this("Default group header") {
        }





        public OLVGroup(string header) {
            Header = header;
            Id = nextId++;
            TitleImage = -1;
            ExtendedImage = -1;
        }
        private static int nextId;

        #endregion

        #region Public properties







        public string BottomDescription {
            get { return bottomDescription; }
            set { bottomDescription = value; }
        }
        private string bottomDescription;




        public bool Collapsed {
            get { return GetOneState(GroupState.LVGS_COLLAPSED); }
            set { SetOneState(value, GroupState.LVGS_COLLAPSED); }
        }




        public bool Collapsible {
            get { return GetOneState(GroupState.LVGS_COLLAPSIBLE); }
            set { SetOneState(value, GroupState.LVGS_COLLAPSIBLE); }
        }





        public IList Contents {
            get { return contents; }
            set { contents = value; }
        }
        private IList contents;




        public bool Created {
            get { return ListView != null; }
        }




        public object ExtendedImage {
            get { return extendedImage; }
            set { extendedImage = value; }
        }
        private object extendedImage;




        public string Footer {
            get { return footer; }
            set { footer = value; }
        }
        private string footer;




        public int GroupId {
            get {
                if (ListViewGroup == null)
                    return Id;


                if (groupIdPropInfo == null) {
                    groupIdPropInfo = typeof(ListViewGroup).GetProperty("ID", 
                        BindingFlags.NonPublic | BindingFlags.Instance);
                    System.Diagnostics.Debug.Assert(groupIdPropInfo != null);
                }

                return groupIdPropInfo.GetValue(ListViewGroup, null) is int groupId ? groupId : -1;
            }
        }
        private static PropertyInfo groupIdPropInfo;




        public string Header {
            get { return header; }
            set { header = value; }
        }
        private string header;




        public HorizontalAlignment HeaderAlignment {
            get { return headerAlignment; }
            set { headerAlignment = value; }
        }
        private HorizontalAlignment headerAlignment;




        public int Id {
            get { return id; }
            set { id = value; }
        }
        private int id;






        public IList<OLVListItem> Items {
            get { return items; }
            set { items = value; }
        }
        private IList<OLVListItem> items = new List<OLVListItem>();





        public object Key {
            get { return key; }
            set { key = value; }
        }
        private object key;





        public ObjectListView ListView {
            get { return listView; }
            protected set { listView = value; }
        }
        private ObjectListView listView;





        public string Name {
            get { return name; }
            set { name = value; }
        }
        private string name;




        public bool Focused
        {
            get { return GetOneState(GroupState.LVGS_FOCUSED); }
            set { SetOneState(value, GroupState.LVGS_FOCUSED); }
        }




        public bool Selected
        {
            get { return GetOneState(GroupState.LVGS_SELECTED); }
            set { SetOneState(value, GroupState.LVGS_SELECTED); }
        }








        public string SubsetTitle {
            get { return subsetTitle; }
            set { subsetTitle = value; }
        }
        private string subsetTitle;




        public string Subtitle {
            get { return subtitle; }
            set { subtitle = value; }
        }
        private string subtitle;




        public IComparable SortValue {
            get { return sortValue; }
            set { sortValue = value; }
        }
        private IComparable sortValue;




        public GroupState State {
            get { return state; }
            set { state = value; }
        }
        private GroupState state;




        public GroupState StateMask {
            get { return stateMask; }
            set { stateMask = value; }
        }
        private GroupState stateMask;







        public bool Subseted {
            get { return GetOneState(GroupState.LVGS_SUBSETED); }
            set { SetOneState(value, GroupState.LVGS_SUBSETED); }
        }




        public object Tag {
            get { return tag; }
            set { tag = value; }
        }
        private object tag;






        public string Task {
            get { return task; }
            set { task = value; }
        }
        private string task;




        public object TitleImage {
            get { return titleImage; }
            set { titleImage = value; }
        }
        private object titleImage;







        public string TopDescription {
            get { return topDescription; }
            set { topDescription = value; }
        }
        private string topDescription;





        public int VirtualItemCount {
            get { return virtualItemCount; }
            set { virtualItemCount = value; }
        }
        private int virtualItemCount;

        #endregion

        #region Protected properties





        protected ListViewGroup ListViewGroup {
            get { return listViewGroup; }
            set { listViewGroup = value; }
        }
        private ListViewGroup listViewGroup;
        #endregion

        #region Calculations/Conversions






        public int GetImageIndex(object imageSelector) {
            if (imageSelector == null || ListView == null || ListView.GroupImageList == null)
                return -1;

            if (imageSelector is Int32)
                return (int)imageSelector;

            if (imageSelector is string imageSelectorAsString)
                return ListView.GroupImageList.Images.IndexOfKey(imageSelectorAsString);

            return -1;
        }





        public override string ToString() {
            return Header;
        }

        #endregion

        #region Commands







        public void InsertGroupNewStyle(ObjectListView olv) {
            ListView = olv;
            NativeMethods.InsertGroup(olv, AsNativeGroup(true));
        }





        public void InsertGroupOldStyle(ObjectListView olv) {
            ListView = olv;


            if (ListViewGroup == null)
                ListViewGroup = new ListViewGroup();
            ListViewGroup.Header = Header;
            ListViewGroup.HeaderAlignment = HeaderAlignment;
            ListViewGroup.Name = Name;


            ListViewGroup.Tag = this; 
            

            olv.Groups.Add(ListViewGroup);


            NativeMethods.SetGroupInfo(olv, GroupId, AsNativeGroup(false));
        }





        public void SetItemsOldStyle() {
            if (Items is not List<OLVListItem> list) {
                foreach (OLVListItem item in Items) {
                    ListViewGroup.Items.Add(item);
                }
            } else {
                ListViewGroup.Items.AddRange(list.ToArray());
            }
        }

        #endregion

        #region Implementation




        internal NativeMethods.LVGROUP2 AsNativeGroup(bool withId) {

            NativeMethods.LVGROUP2 group = new NativeMethods.LVGROUP2();
            group.cbSize = (uint)Marshal.SizeOf(typeof(NativeMethods.LVGROUP2));
            group.mask = (uint)(GroupMask.LVGF_HEADER ^ GroupMask.LVGF_ALIGN ^ GroupMask.LVGF_STATE);
            group.pszHeader = Header;
            group.uAlign = (uint)HeaderAlignment;
            group.stateMask = (uint)StateMask;
            group.state = (uint)State;

            if (withId) {
                group.iGroupId = GroupId;
                group.mask ^= (uint)GroupMask.LVGF_GROUPID;
            }

            if (!String.IsNullOrEmpty(Footer)) {
                group.pszFooter = Footer;
                group.mask ^= (uint)GroupMask.LVGF_FOOTER;
            }

            if (!String.IsNullOrEmpty(Subtitle)) {
                group.pszSubtitle = Subtitle;
                group.mask ^= (uint)GroupMask.LVGF_SUBTITLE;
            }

            if (!String.IsNullOrEmpty(Task)) {
                group.pszTask = Task;
                group.mask ^= (uint)GroupMask.LVGF_TASK;
            }

            if (!String.IsNullOrEmpty(TopDescription)) {
                group.pszDescriptionTop = TopDescription;
                group.mask ^= (uint)GroupMask.LVGF_DESCRIPTIONTOP;
            }

            if (!String.IsNullOrEmpty(BottomDescription)) {
                group.pszDescriptionBottom = BottomDescription;
                group.mask ^= (uint)GroupMask.LVGF_DESCRIPTIONBOTTOM;
            }

            int imageIndex = GetImageIndex(TitleImage);
            if (imageIndex >= 0) {
                group.iTitleImage = imageIndex;
                group.mask ^= (uint)GroupMask.LVGF_TITLEIMAGE;
            }

            imageIndex = GetImageIndex(ExtendedImage);
            if (imageIndex >= 0) {
                group.iExtendedImage = imageIndex;
                group.mask ^= (uint)GroupMask.LVGF_EXTENDEDIMAGE;
            }

            if (!String.IsNullOrEmpty(SubsetTitle)) {
                group.pszSubsetTitle = SubsetTitle;
                group.mask ^= (uint)GroupMask.LVGF_SUBSET;
            }

            if (VirtualItemCount > 0) {
                group.cItems = VirtualItemCount;
                group.mask ^= (uint)GroupMask.LVGF_ITEMS;
            }

            return group;
        }

        private bool GetOneState(GroupState mask) {
            if (Created)
                State = GetState();
            return (State & mask) == mask;
        }




        protected GroupState GetState() {
            return NativeMethods.GetGroupState(ListView, GroupId, GroupState.LVGS_ALL);
        }




        protected int SetState(GroupState newState, GroupState mask) {
            NativeMethods.LVGROUP2 group = new NativeMethods.LVGROUP2();
            group.cbSize = ((uint)Marshal.SizeOf(typeof(NativeMethods.LVGROUP2)));
            group.mask = (uint)GroupMask.LVGF_STATE;
            group.state = (uint)newState;
            group.stateMask = (uint)mask;
            return NativeMethods.SetGroupInfo(ListView, GroupId, group);
        }

        private void SetOneState(bool value, GroupState mask)
        {
            StateMask ^= mask;
            if (value)
                State ^= mask;
            else
                State &= ~mask;

            if (Created)
                SetState(State, mask);
        }

        #endregion

    }
}
