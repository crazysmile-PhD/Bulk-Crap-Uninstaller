/*
 * FastObjectListView - A listview that behaves like an ObjectListView but has the speed of a virtual list
 *
 * Author: Phillip Piper
 * Date: 27/09/2008 9:15 AM
 *
 * Change log:
 * 2014-10-15   JPP  - Fire Filter event when applying filters
 * v2.8
 * 2012-06-11   JPP  - Added more efficient version of FilteredObjects
 * v2.5.1
 * 2011-04-25   JPP  - Fixed problem with removing objects from filtered or sorted list
 * v2.4
 * 2010-04-05   JPP  - Added filtering
 * v2.3
 * 2009-08-27   JPP  - Added GroupingStrategy
 *                   - Added optimized Objects property
 * v2.2.1
 * 2009-01-07   JPP  - Made all public and protected methods virtual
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
using System.Windows.Forms;

namespace BrightIdeasSoftware
{
















    public class FastObjectListView : VirtualObjectListView
    {



        public FastObjectListView() {
            VirtualListDataSource = new FastObjectListDataSource(this);
            GroupingStrategy = new FastListGroupingStrategy();
        }




        [Browsable(false),
            DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public override IEnumerable FilteredObjects {
            get {

                return ((FastObjectListDataSource)VirtualListDataSource).FilteredObjectList;
            }
        }













        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public override IEnumerable Objects {
            get {

                return ((FastObjectListDataSource)VirtualListDataSource).ObjectList;
            }
            set { base.Objects = value; }
        }







        public override void MoveObjects(int index, ICollection modelObjects) {
            if (InvokeRequired) {
                Invoke((MethodInvoker)delegate() { MoveObjects(index, modelObjects); });
                return;
            }



            int displacedObjectCount = 0;
            foreach (object modelObject in modelObjects) {
                int i = IndexOf(modelObject);
                if (i >= 0 && i <= index)
                    displacedObjectCount++;
            }
            index -= displacedObjectCount;

            BeginUpdate();
            try {
                RemoveObjects(modelObjects);
                InsertObjects(index, modelObjects);
            }
            finally {
                EndUpdate();
            }
        }







        public override void Unsort() {
            ShowGroups = false;
            PrimarySortColumn = null;
            PrimarySortOrder = SortOrder.None;
            SetObjects(Objects);
        }
    }








    public class FastObjectListDataSource : AbstractVirtualListDataSource
    {




        public FastObjectListDataSource(FastObjectListView listView)
            : base(listView) {
        }

        #region IVirtualListDataSource Members






        public override object GetNthObject(int n) {
            if (n >= 0 && n < filteredObjectList.Count)
                return filteredObjectList[n];
            
            return null;
        }





        public override int GetObjectCount() {
            return filteredObjectList.Count;
        }






        public override int GetObjectIndex(object model) {
            int index;

            if (model != null && objectsToIndexMap.TryGetValue(model, out index))
                return index;
            
            return -1;
        }









        public override int SearchText(string text, int first, int last, OLVColumn column) {
            if (first <= last) {
                for (int i = first; i <= last; i++) {
                    string data = column.GetStringValue(listView.GetNthItemInDisplayOrder(i).RowObject);
                    if (data.StartsWith(text, StringComparison.CurrentCultureIgnoreCase))
                        return i;
                }
            } else {
                for (int i = first; i >= last; i--) {
                    string data = column.GetStringValue(listView.GetNthItemInDisplayOrder(i).RowObject);
                    if (data.StartsWith(text, StringComparison.CurrentCultureIgnoreCase))
                        return i;
                }
            }

            return -1;
        }






        public override void Sort(OLVColumn column, SortOrder sortOrder) {
            if (sortOrder != SortOrder.None) {
                ModelObjectComparer comparer = new ModelObjectComparer(column, sortOrder, listView.SecondarySortColumn, listView.SecondarySortOrder);
                fullObjectList.Sort(comparer);
                filteredObjectList.Sort(comparer);
            }
            RebuildIndexMap();
        }





        public override void AddObjects(ICollection modelObjects) {
            foreach (object modelObject in modelObjects) {
                if (modelObject != null)
                    fullObjectList.Add(modelObject);
            }
            FilterObjects();
            RebuildIndexMap();
        }






        public override void InsertObjects(int index, ICollection modelObjects) {
            fullObjectList.InsertRange(index, modelObjects);
            FilterObjects();
            RebuildIndexMap();
        }





        public override void RemoveObjects(ICollection modelObjects) {


            List<int> indicesToRemove = new List<int>();
            foreach (object modelObject in modelObjects) {
                int i = GetObjectIndex(modelObject);
                if (i >= 0)
                    indicesToRemove.Add(i);
            }




            indicesToRemove.Sort();
            indicesToRemove.Reverse();

            foreach (int i in indicesToRemove) 
                listView.SelectedIndices.Remove(i);


            foreach (object modelObject in modelObjects)
                fullObjectList.Remove(modelObject);

            FilterObjects();
            RebuildIndexMap();
        }





        public override void SetObjects(IEnumerable collection) {
            ArrayList newObjects = ObjectListView.EnumerableToArray(collection, true);

            fullObjectList = newObjects;
            FilterObjects();
            RebuildIndexMap();
        }






        public override void UpdateObject(int index, object modelObject) {
            if (index < 0 || index >= filteredObjectList.Count)
                return;

            int i = fullObjectList.IndexOf(filteredObjectList[index]);
            if (i < 0)
                return;

            if (ReferenceEquals(fullObjectList[i], modelObject))
                return;

            fullObjectList[i] = modelObject;
            filteredObjectList[index] = modelObject;
            objectsToIndexMap[modelObject] = index;
        }

        private ArrayList fullObjectList = new();
        private ArrayList filteredObjectList = new();
        private IModelFilter modelFilter;
        private IListFilter listFilter;

        #endregion

        #region IFilterableDataSource Members






        public override void ApplyFilters(IModelFilter iModelFilter, IListFilter iListFilter) {
            modelFilter = iModelFilter;
            listFilter = iListFilter;
            SetObjects(fullObjectList);
        }

        #endregion

        #region Implementation





        public ArrayList ObjectList {
            get { return fullObjectList; }
        }




        public ArrayList FilteredObjectList {
            get { return filteredObjectList; }
        }




        protected void RebuildIndexMap() {
            objectsToIndexMap.Clear();
            for (int i = 0; i < filteredObjectList.Count; i++)
                objectsToIndexMap[filteredObjectList[i]] = i;
        }
        readonly Dictionary<Object, int> objectsToIndexMap = new();




        protected void FilterObjects() {


            if (!listView.UseFiltering) {
                filteredObjectList = new ArrayList(fullObjectList);
                return;
            }

            // Tell the world to filter the objects. If they do so, don't do anything else
            // ReSharper disable PossibleMultipleEnumeration
            FilterEventArgs args = new FilterEventArgs(fullObjectList);
            listView.OnFilter(args);
            if (args.FilteredObjects != null) {
                filteredObjectList = ObjectListView.EnumerableToArray(args.FilteredObjects, false);
                return;
            }

            IEnumerable objects = (listFilter == null) ?
                fullObjectList : listFilter.Filter(fullObjectList);


            if (modelFilter == null) {
                filteredObjectList = ObjectListView.EnumerableToArray(objects, false);
            } else {
                filteredObjectList = new ArrayList();
                foreach (object model in objects) {
                    if (modelFilter.Filter(model))
                        filteredObjectList.Add(model);
                }
            }
        }

        #endregion
    }

}
