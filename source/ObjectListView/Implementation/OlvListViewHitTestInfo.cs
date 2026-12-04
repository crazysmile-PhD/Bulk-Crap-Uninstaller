/*
 * OlvListViewHitTestInfo - All information gathered during a OlvHitTest() operation
 *
 * Author: Phillip Piper
 * Date: 31-March-2011 5:53 pm
 *
 * Change log:
 * 2011-03-31  JPP  - Split into its own file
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
using System.Windows.Forms;

namespace BrightIdeasSoftware {




    public enum HitTestLocation {



        Nothing,




        Text,




        Image,




        CheckBox,




        ExpandButton,




        Button,




        InCell,




        UserDefined,




        GroupExpander,




        Group,




        Header,




        HeaderCheckBox,




        HeaderDivider,
    }




    [Flags]
    public enum HitTestLocationEx {



        LVHT_NOWHERE = 0x00000001,



        LVHT_ONITEMICON = 0x00000002,



        LVHT_ONITEMLABEL = 0x00000004,



        LVHT_ONITEMSTATEICON = 0x00000008,



        LVHT_ONITEM = (LVHT_ONITEMICON | LVHT_ONITEMLABEL | LVHT_ONITEMSTATEICON),




        LVHT_ABOVE = 0x00000008,



        LVHT_BELOW = 0x00000010,



        LVHT_TORIGHT = 0x00000020,



        LVHT_TOLEFT = 0x00000040,




        LVHT_EX_GROUP_HEADER = 0x10000000,



        LVHT_EX_GROUP_FOOTER = 0x20000000,



        LVHT_EX_GROUP_COLLAPSE = 0x40000000,



        LVHT_EX_GROUP_BACKGROUND = -2147483648,



        LVHT_EX_GROUP_STATEICON = 0x01000000,



        LVHT_EX_GROUP_SUBSETLINK = 0x02000000,



        LVHT_EX_GROUP = (LVHT_EX_GROUP_BACKGROUND | LVHT_EX_GROUP_COLLAPSE | LVHT_EX_GROUP_FOOTER | LVHT_EX_GROUP_HEADER | LVHT_EX_GROUP_STATEICON | LVHT_EX_GROUP_SUBSETLINK),



        LVHT_EX_GROUP_MINUS_FOOTER_AND_BKGRD = (LVHT_EX_GROUP_COLLAPSE | LVHT_EX_GROUP_HEADER | LVHT_EX_GROUP_STATEICON | LVHT_EX_GROUP_SUBSETLINK),



        LVHT_EX_ONCONTENTS = 0x04000000,



        LVHT_EX_FOOTER = 0x08000000,
    }







    public class OlvListViewHitTestInfo {




        public OlvListViewHitTestInfo(OLVListItem olvListItem, OLVListSubItem subItem, int flags, OLVGroup group, int iColumn)
        {
            item = olvListItem;
            this.subItem = subItem;
            location = ConvertNativeFlagsToDotNetLocation(olvListItem, flags);
            HitTestLocationEx = (HitTestLocationEx)flags;
            Group = group;
            ColumnIndex = iColumn;
            ListView = olvListItem == null ? null : (ObjectListView)olvListItem.ListView;

            switch (location) {
                case ListViewHitTestLocations.StateImage:
                    HitTestLocation = HitTestLocation.CheckBox;
                    break;
                case ListViewHitTestLocations.Image:
                    HitTestLocation = HitTestLocation.Image;
                    break;
                case ListViewHitTestLocations.Label:
                    HitTestLocation = HitTestLocation.Text;
                    break;
                default:
                    if ((HitTestLocationEx & HitTestLocationEx.LVHT_EX_GROUP_COLLAPSE) == HitTestLocationEx.LVHT_EX_GROUP_COLLAPSE)
                        HitTestLocation = HitTestLocation.GroupExpander;
                    else if ((HitTestLocationEx & HitTestLocationEx.LVHT_EX_GROUP_MINUS_FOOTER_AND_BKGRD) != 0)
                        HitTestLocation = HitTestLocation.Group;
                    else
                        HitTestLocation = HitTestLocation.Nothing;
                    break;
            }
        }




        public OlvListViewHitTestInfo(ObjectListView olv, int iColumn, bool isOverCheckBox, int iDivider) {
            ListView = olv;
            ColumnIndex = iColumn;
            HeaderDividerIndex = iDivider;
            HitTestLocation = isOverCheckBox ? HitTestLocation.HeaderCheckBox : (iDivider < 0 ? HitTestLocation.Header : HitTestLocation.HeaderDivider);
        }

        private static ListViewHitTestLocations ConvertNativeFlagsToDotNetLocation(OLVListItem hitItem, int flags)
        {









            if ((8 & flags) == 8)
                return (ListViewHitTestLocations)(0xf7 & flags | (hitItem == null ? 0x100 : 0x200));


            return (ListViewHitTestLocations)(flags & 0xffff);
        }

        #region Public fields




        public HitTestLocation HitTestLocation;




        public HitTestLocationEx HitTestLocationEx;




        public OLVGroup Group;




        public Object UserData;

        #endregion

        #region Public read-only properties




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




        public ListViewHitTestLocations Location {
            get { return location; }
            internal set { location = value; }
        }
        private ListViewHitTestLocations location;




        public ObjectListView ListView {
            get { return listView; }
            internal set { listView = value; }
        }
        private ObjectListView listView;




        public Object RowObject {
            get {
                return Item == null ? null : Item.RowObject;
            }
        }




        public int RowIndex {
            get { return Item == null ? -1 : Item.Index; }
        }




        public int ColumnIndex {
            get { return columnIndex; }
            internal set { columnIndex = value; }
        }
        private int columnIndex;




        public int HeaderDividerIndex {
            get { return headerDividerIndex; }
            internal set { headerDividerIndex = value; }
        }
        private int headerDividerIndex = -1;




        public OLVColumn Column {
            get {
                int index = ColumnIndex;
                return index < 0 || ListView == null ? null : ListView.GetColumn(index);
            }
        }

        #endregion








        public override string ToString()
        {
            return string.Format("HitTestLocation: {0}, HitTestLocationEx: {1}, Item: {2}, SubItem: {3}, Location: {4}, Group: {5}, ColumnIndex: {6}", 
                HitTestLocation, HitTestLocationEx, item, subItem, location, Group, ColumnIndex);
        }

        internal class HeaderHitTestInfo
        {
            public int ColumnIndex;
            public bool IsOverCheckBox;
            public int OverDividerIndex;
        }
    }
}
