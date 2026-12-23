/*
 * GroupingParameters - All the data that is used to create groups in an ObjectListView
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

using System.Collections.Generic;
using System.Windows.Forms;

namespace BrightIdeasSoftware {




    public class GroupingParameters {













        public GroupingParameters(ObjectListView olv, OLVColumn groupByColumn, SortOrder groupByOrder,
            OLVColumn column, SortOrder order, OLVColumn secondaryColumn, SortOrder secondaryOrder,
            string titleFormat, string titleSingularFormat, bool sortItemsByPrimaryColumn) {
            ListView = olv;
            GroupByColumn = groupByColumn;
            GroupByOrder = groupByOrder;
            PrimarySort = column;
            PrimarySortOrder = order;
            SecondarySort = secondaryColumn;
            SecondarySortOrder = secondaryOrder;
            SortItemsByPrimaryColumn = sortItemsByPrimaryColumn;
            TitleFormat = titleFormat;
            TitleSingularFormat = titleSingularFormat;
        }




        public ObjectListView ListView {
            get { return listView; }
            set { listView = value; }
        }
        private ObjectListView listView;




        public OLVColumn GroupByColumn {
            get { return groupByColumn; }
            set { groupByColumn = value; }
        }
        private OLVColumn groupByColumn;




        public SortOrder GroupByOrder {
            get { return groupByOrder; }
            set { groupByOrder = value; }
        }
        private SortOrder groupByOrder;




        public IComparer<OLVGroup> GroupComparer {
            get { return groupComparer; }
            set { groupComparer = value; }
        }
        private IComparer<OLVGroup> groupComparer;




        public IComparer<OLVListItem> ItemComparer {
            get { return itemComparer; }
            set { itemComparer = value; }
        }
        private IComparer<OLVListItem> itemComparer;




        public OLVColumn PrimarySort {
            get { return primarySort; }
            set { primarySort = value; }
        }
        private OLVColumn primarySort;




        public SortOrder PrimarySortOrder {
            get { return primarySortOrder; }
            set { primarySortOrder = value; }
        }
        private SortOrder primarySortOrder;




        public OLVColumn SecondarySort {
            get { return secondarySort; }
            set { secondarySort = value; }
        }
        private OLVColumn secondarySort;




        public SortOrder SecondarySortOrder {
            get { return secondarySortOrder; }
            set { secondarySortOrder = value; }
        }
        private SortOrder secondarySortOrder;




        public string TitleFormat {
            get { return titleFormat; }
            set { titleFormat = value; }
        }
        private string titleFormat;




        public string TitleSingularFormat {
            get { return titleSingularFormat; }
            set { titleSingularFormat = value; }
        }
        private string titleSingularFormat;




        public bool SortItemsByPrimaryColumn {
            get { return sortItemsByPrimaryColumn; }
            set { sortItemsByPrimaryColumn = value; }
        }
        private bool sortItemsByPrimaryColumn;
    }
}
