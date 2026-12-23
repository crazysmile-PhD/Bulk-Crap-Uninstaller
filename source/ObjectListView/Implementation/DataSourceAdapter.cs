/*
 * DataSourceAdapter - A helper class that translates DataSource events for an ObjectListView
 *
 * Author: Phillip Piper
 * Date: 20/09/2010 7:42 AM
 *
 * Change log:
 * v2.9
 * 2015-10-31  JPP  - Put back sanity check on upper limit of source items
 * 2015-02-02  JPP  - Made CreateColumnsFromSource() only rebuild columns when new ones were added
 * v2.8.1
 * 2014-11-23  JPP  - Honour initial CurrencyManager.Position when setting DataSource.
 * 2014-10-27  JPP  - Fix issue where SelectedObject was not sync'ed with CurrencyManager.Position (SF #129)
 * v2.6
 * 2012-08-16  JPP  - Unify common column creation functionality with Generator when possible
 * 
 * 2010-09-20  JPP  - Initial version
 * 
 * Copyright (C) 2010-2014 Phillip Piper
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
using System.ComponentModel;
using System.Data;
using System.Windows.Forms;
using System.Diagnostics;

namespace BrightIdeasSoftware
{



    public class DataSourceAdapter : IDisposable
    {
        #region Life and death




        public DataSourceAdapter(ObjectListView olv) {
            ListView = olv ?? throw new ArgumentNullException("olv");
            // ReSharper disable once DoNotCallOverridableMethodsInConstructor
            BindListView(ListView);
        }




        ~DataSourceAdapter() {
            Dispose(false);
        }




        public void Dispose() {
            Dispose(true);
            GC.SuppressFinalize(this);
        }




        public virtual void Dispose(bool fromUser) {
            UnbindListView(ListView);
            UnbindDataSource();
        }

        #endregion

        #region Public Properties






        public bool AutoGenerateColumns {
            get { return autoGenerateColumns; }
            set { autoGenerateColumns = value; }
        }
        private bool autoGenerateColumns = true;




        public virtual Object DataSource {
            get { return dataSource; }
            set {
                dataSource = value;
                RebindDataSource(true);
            }
        }
        private Object dataSource;





        public virtual string DataMember {
            get { return dataMember; }
            set {
                if (dataMember != value) {
                    dataMember = value;
                    RebindDataSource();
                }
            }
        }
        private string dataMember = "";




        public ObjectListView ListView {
            get { return listView; }
            internal set { listView = value; }
        }
        private ObjectListView listView;

        #endregion

        #region Implementation properties




        protected CurrencyManager CurrencyManager {
            get { return currencyManager; }
            set { currencyManager = value; }
        }
        private CurrencyManager currencyManager;

        #endregion

        #region Binding and unbinding





        protected virtual void BindListView(ObjectListView olv) {
            if (olv == null)
                return;

            olv.Freezing += new EventHandler<FreezeEventArgs>(HandleListViewFreezing);
            olv.SelectionChanged += new EventHandler(HandleListViewSelectionChanged);
            olv.BindingContextChanged += new EventHandler(HandleListViewBindingContextChanged);
        }





        protected virtual void UnbindListView(ObjectListView olv) {
            if (olv == null)
                return;

            olv.Freezing -= new EventHandler<FreezeEventArgs>(HandleListViewFreezing);
            olv.SelectionChanged -= new EventHandler(HandleListViewSelectionChanged);
            olv.BindingContextChanged -= new EventHandler(HandleListViewBindingContextChanged);
        }




        protected virtual void BindDataSource() {
            if (CurrencyManager == null)
                return;

            CurrencyManager.MetaDataChanged += new EventHandler(HandleCurrencyManagerMetaDataChanged);
            CurrencyManager.PositionChanged += new EventHandler(HandleCurrencyManagerPositionChanged);
            CurrencyManager.ListChanged += new ListChangedEventHandler(CurrencyManagerListChanged);
        }




        protected virtual void UnbindDataSource() {
            if (CurrencyManager == null)
                return;

            CurrencyManager.MetaDataChanged -= new EventHandler(HandleCurrencyManagerMetaDataChanged);
            CurrencyManager.PositionChanged -= new EventHandler(HandleCurrencyManagerPositionChanged);
            CurrencyManager.ListChanged -= new ListChangedEventHandler(CurrencyManagerListChanged);
        }

        #endregion

        #region Initialization




        protected virtual void RebindDataSource() {
            RebindDataSource(false);
        }




        protected virtual void RebindDataSource(bool forceDataInitialization) {

            CurrencyManager tempCurrencyManager = null;
            if (ListView != null && ListView.BindingContext != null && DataSource != null) {
                tempCurrencyManager = ListView.BindingContext[DataSource, DataMember] as CurrencyManager;
            }


            if (CurrencyManager != tempCurrencyManager) {
                UnbindDataSource();
                CurrencyManager = tempCurrencyManager;
                BindDataSource();


                forceDataInitialization = true;
            }

            if (forceDataInitialization)
                InitializeDataSource();
        }




        protected virtual void InitializeDataSource() {
            if (ListView.Frozen || CurrencyManager == null)
                return;

            CreateColumnsFromSource();
            CreateMissingAspectGettersAndPutters();
            SetListContents();
            ListView.AutoSizeColumns();


            HandleCurrencyManagerPositionChanged(null, null);
        }




        protected virtual void SetListContents() {
            ListView.Objects = CurrencyManager.List;
        }







        protected virtual void CreateColumnsFromSource() {
            if (CurrencyManager == null)
                return;



            if (ListView.IsDesignMode)
                return;


            if (!AutoGenerateColumns)
                return;


            Generator generator = Generator.Instance as Generator ?? new Generator();

            PropertyDescriptorCollection properties = CurrencyManager.GetItemProperties();
            if (properties.Count == 0)
                return;

            bool wereColumnsAdded = false;
            foreach (PropertyDescriptor property in properties) {

                if (!ShouldCreateColumn(property))
                    continue;


                OLVColumn column = generator.MakeColumnFromPropertyDescriptor(property);
                ConfigureColumn(column, property);


                ListView.AllColumns.Add(column);
                wereColumnsAdded = true;
            }

            if (wereColumnsAdded)
                generator.PostCreateColumns(ListView);
        }







        protected virtual bool ShouldCreateColumn(PropertyDescriptor property) {


            if (ListView.AllColumns.Exists(delegate(OLVColumn x) { return x.AspectName == property.Name; }))
                return false;



            if (property.PropertyType == typeof(IBindingList))
                return false;


            return property.Attributes[typeof(OLVIgnoreAttribute)] == null;
        }







        protected virtual void ConfigureColumn(OLVColumn column, PropertyDescriptor property) {

            column.LastDisplayIndex = ListView.AllColumns.Count;



            if (property.PropertyType == typeof(Byte[]))
                column.Renderer = new ImageRenderer();
        }





        protected virtual void CreateMissingAspectGettersAndPutters() {
            foreach (OLVColumn x in ListView.AllColumns) {
                OLVColumn column = x;
                if (column.AspectGetter == null && !String.IsNullOrEmpty(column.AspectName)) {
                    column.AspectGetter = delegate(object row) {

                        if (row is not DataRowView drv) 
                            return column.GetAspectByName(row);
                        return (drv.Row.RowState == DataRowState.Detached) ? null : drv[column.AspectName];
                    };
                }
                if (column.IsEditable && column.AspectPutter == null && !String.IsNullOrEmpty(column.AspectName)) {
                    column.AspectPutter = delegate(object row, object newValue) {

                        if (row is not DataRowView drv)
                            column.PutAspectByName(row, newValue);
                        else {
                            if (drv.Row.RowState != DataRowState.Detached)
                                drv[column.AspectName] = newValue;
                        }
                    };
                }
            }
        }

        #endregion

        #region Event Handlers












        protected virtual void CurrencyManagerListChanged(object sender, ListChangedEventArgs e) {
            Debug.Assert(sender == CurrencyManager);


            if (ListView.Frozen)
                return;


            Stopwatch sw = Stopwatch.StartNew();
            switch (e.ListChangedType) {

                case ListChangedType.Reset:
                    HandleListChangedReset(e);
                    break;

                case ListChangedType.ItemChanged:
                    HandleListChangedItemChanged(e);
                    break;

                case ListChangedType.ItemAdded:
                    HandleListChangedItemAdded(e);
                    break;


                case ListChangedType.ItemDeleted:
                    HandleListChangedItemDeleted(e);
                    break;


                case ListChangedType.ItemMoved:
                    HandleListChangedItemMoved(e);
                    break;



                case ListChangedType.PropertyDescriptorAdded:
                case ListChangedType.PropertyDescriptorChanged:
                case ListChangedType.PropertyDescriptorDeleted:
                    HandleListChangedMetadataChanged(e);
                    break;
            }
            sw.Stop();
            Debug.WriteLine(String.Format("PERF - Processing {0} event on {1} rows took {2}ms", e.ListChangedType, ListView.GetItemCount(), sw.ElapsedMilliseconds));

        }





        protected virtual void HandleListChangedMetadataChanged(ListChangedEventArgs e) {
            InitializeDataSource();
        }





        protected virtual void HandleListChangedItemMoved(ListChangedEventArgs e) {

            InitializeDataSource();
        }





        protected virtual void HandleListChangedItemDeleted(ListChangedEventArgs e) {
            InitializeDataSource();
        }





        protected virtual void HandleListChangedItemAdded(ListChangedEventArgs e) {






            Object newRow = CurrencyManager.List[e.NewIndex];
            if (newRow is not DataRowView drv || !drv.IsNew) {



                InitializeDataSource();
            }
        }





        protected virtual void HandleListChangedReset(ListChangedEventArgs e) {

            InitializeDataSource();
        }








        protected virtual void HandleListChangedItemChanged(ListChangedEventArgs e) {


           
            Object changedRow = CurrencyManager.List[e.NewIndex];
            ListView.RefreshObject(changedRow);
        }










        protected virtual void HandleCurrencyManagerMetaDataChanged(object sender, EventArgs e) {
            InitializeDataSource();
        }








        protected virtual void HandleCurrencyManagerPositionChanged(object sender, EventArgs e) {
            int index = CurrencyManager.Position;


            if (index < 0 || index >= ListView.GetItemCount())
                return;



            if (isChangingIndex)
                return;

            try {
                isChangingIndex = true;
                ChangePosition(index);
            }
            finally {
                isChangingIndex = false;
            }
        }
        private bool isChangingIndex = false;






        protected virtual void ChangePosition(int index) {

            ListView.SelectedObject = CurrencyManager.List[index];


            if (ListView.SelectedIndices.Count > 0)
                ListView.EnsureVisible(ListView.SelectedIndices[0]);
        }

        #endregion

        #region ObjectListView event handlers







        protected virtual void HandleListViewSelectionChanged(object sender, EventArgs e) {

            if (isChangingIndex)
                return;


            if (CurrencyManager == null)
                return;




            if (ListView.SelectedIndices.Count != 1)
                return;

            try {
                isChangingIndex = true;



                CurrencyManager.Position = CurrencyManager.List.IndexOf(ListView.SelectedObject);
            } finally {
                isChangingIndex = false;
            }
        }






        protected virtual void HandleListViewFreezing(object sender, FreezeEventArgs e) {
            if (!alreadyFreezing && e.FreezeLevel == 0) {
                try {
                    alreadyFreezing = true;
                    RebindDataSource(true);
                } finally {
                    alreadyFreezing = false;
                }
            }
        }
        private bool alreadyFreezing = false;






        protected virtual void HandleListViewBindingContextChanged(object sender, EventArgs e) {
            RebindDataSource(false);
        }

        #endregion
    }
}
