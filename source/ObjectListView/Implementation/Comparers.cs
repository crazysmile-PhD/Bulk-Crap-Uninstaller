/*
 * Comparers - Various Comparer classes used within ObjectListView
 *
 * Author: Phillip Piper
 * Date: 25/11/2008 17:15 
 *
 * Change log:
 * v2.8.1
 * 2014-12-03  JPP  - Added StringComparer
 * v2.3
 * 2009-08-24  JPP  - Added OLVGroupComparer
 * 2009-06-01  JPP  - ModelObjectComparer would crash if secondary sort column was null.
 * 2008-12-20  JPP  - Fixed bug with group comparisons when a group key was null (SF#2445761)
 * 2008-11-25  JPP  Initial version
 *
 * TO DO:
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
using System.Windows.Forms;

namespace BrightIdeasSoftware
{










    public class ColumnComparer : IComparer, IComparer<OLVListItem>
    {




        public static StringCompareDelegate StringComparer
        {
            get { return stringComparer; }
            set { stringComparer = value; }
        }
        private static StringCompareDelegate stringComparer;







        public ColumnComparer(OLVColumn col, SortOrder order)
        {
            column = col;
            sortOrder = order;
        }










        public ColumnComparer(OLVColumn col, SortOrder order, OLVColumn col2, SortOrder order2)
            : this(col, order)
        {

            if (col != col2)
                secondComparer = new ColumnComparer(col2, order2);
        }







        public int Compare(object x, object y)
        {
            return Compare((OLVListItem)x, (OLVListItem)y);
        }







        public int Compare(OLVListItem x, OLVListItem y)
        {
            if (sortOrder == SortOrder.None)
                return 0;

            int result = 0;
            object x1 = column.GetValue(x.RowObject);
            object y1 = column.GetValue(y.RowObject);


            bool xIsNull = (x1 == null || x1 == DBNull.Value);
            bool yIsNull = (y1 == null || y1 == DBNull.Value);
            if (xIsNull || yIsNull) {
                if (xIsNull && yIsNull)
                    result = 0;
                else
                    result = (xIsNull ? -1 : 1);
            } else {
                result = CompareValues(x1, y1);
            }

            if (sortOrder == SortOrder.Descending)
                result = 0 - result;


            if (result == 0 && secondComparer != null)
                result = secondComparer.Compare(x, y);

            return result;
        }







        public int CompareValues(object x, object y)
        {

            if (x is string xAsString)
                return CompareStrings(xAsString, y as String);

            return x is IComparable comparable ? comparable.CompareTo(y) : 0;
        }

        private static int CompareStrings(string x, string y)
        {
            if (StringComparer == null)
                return String.Compare(x, y, StringComparison.CurrentCultureIgnoreCase);
            else
                return StringComparer(x, y);
        }

        private OLVColumn column;
        private SortOrder sortOrder;
        private ColumnComparer secondComparer;
    }






    public class OLVGroupComparer : IComparer<OLVGroup>
    {




        public OLVGroupComparer(SortOrder order) {
            sortOrder = order;
        }








        public int Compare(OLVGroup x, OLVGroup y) {


            int result;
            if (x.SortValue != null && y.SortValue != null)
                result = x.SortValue.CompareTo(y.SortValue);
            else
                result = String.Compare(x.Header, y.Header, StringComparison.CurrentCultureIgnoreCase);

            if (sortOrder == SortOrder.Descending)
                result = 0 - result;

            return result;
        }

        private SortOrder sortOrder;
    }








    public class ModelObjectComparer : IComparer, IComparer<object>
    {




        public static StringCompareDelegate StringComparer
        {
            get { return stringComparer; }
            set { stringComparer = value; }
        }
        private static StringCompareDelegate stringComparer;






        public ModelObjectComparer(OLVColumn col, SortOrder order)
        {
            column = col;
            sortOrder = order;
        }








        public ModelObjectComparer(OLVColumn col, SortOrder order, OLVColumn col2, SortOrder order2)
            : this(col, order)
        {

            if (col != col2 && col2 != null && order2 != SortOrder.None)
                secondComparer = new ModelObjectComparer(col2, order2);
        }







        public int Compare(object x, object y)
        {
            int result = 0;
            object x1 = column.GetValue(x);
            object y1 = column.GetValue(y);

            if (sortOrder == SortOrder.None)
                return 0;


            bool xIsNull = (x1 == null || x1 == DBNull.Value);
            bool yIsNull = (y1 == null || y1 == DBNull.Value);
            if (xIsNull || yIsNull) {
                if (xIsNull && yIsNull)
                    result = 0;
                else
                    result = (xIsNull ? -1 : 1);
            } else {
                result = CompareValues(x1, y1);
            }

            if (sortOrder == SortOrder.Descending)
                result = 0 - result;


            if (result == 0 && secondComparer != null)
                result = secondComparer.Compare(x, y);

            return result;
        }







        public int CompareValues(object x, object y)
        {

            if (x is string xStr)
                return CompareStrings(xStr, y as String);

            return x is IComparable comparable ? comparable.CompareTo(y) : 0;
        }

        private static int CompareStrings(string x, string y)
        {
            if (StringComparer == null)
                return String.Compare(x, y, StringComparison.CurrentCultureIgnoreCase);
            else
                return StringComparer(x, y);
        }

        private OLVColumn column;
        private SortOrder sortOrder;
        private ModelObjectComparer secondComparer;

        #region IComparer<object> Members

        #endregion
    }

}