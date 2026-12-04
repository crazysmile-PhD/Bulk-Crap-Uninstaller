using System.Collections;
using System.ComponentModel;

namespace BrightIdeasSoftware
{




    public class TreeDataSourceAdapter : DataSourceAdapter
    {
        #region Life and death





        public TreeDataSourceAdapter(DataTreeListView tlv)
            : base(tlv) {
            treeListView = tlv;
            treeListView.CanExpandGetter = delegate(object model) { return CalculateHasChildren(model); };
            treeListView.ChildrenGetter = delegate(object model) { return CalculateChildren(model); };
        }

        #endregion

        #region Properties












        public virtual string KeyAspectName {
            get { return keyAspectName; }
            set {
                if (keyAspectName == value)
                    return;
                keyAspectName = value;
                keyMunger = new Munger(KeyAspectName);
                InitializeDataSource();
            }
        }
        private string keyAspectName;
















        public virtual string ParentKeyAspectName {
            get { return parentKeyAspectName; }
            set {
                if (parentKeyAspectName == value)
                    return;
                parentKeyAspectName = value;
                parentKeyMunger = new Munger(ParentKeyAspectName);
                InitializeDataSource();
            }
        }
        private string parentKeyAspectName;
















        public virtual object RootKeyValue {
            get { return rootKeyValue; }
            set {
                if (Equals(rootKeyValue, value))
                    return;
                rootKeyValue = value;
                InitializeDataSource();
            }
        }
        private object rootKeyValue;







        public virtual bool ShowKeyColumns {
            get { return showKeyColumns; }
            set { showKeyColumns = value; }
        }
        private bool showKeyColumns = true;


        #endregion

        #region Implementation properties




        protected DataTreeListView TreeListView {
            get { return treeListView; }
        }
        private readonly DataTreeListView treeListView;

        #endregion

        #region Implementation




        protected override void InitializeDataSource() {
            base.InitializeDataSource();
            TreeListView.RebuildAll(true);
        }




        protected override void SetListContents() {
            TreeListView.Roots = CalculateRoots();
        }






        protected override bool ShouldCreateColumn(PropertyDescriptor property) {

            if (!ShowKeyColumns && (property.Name == KeyAspectName || property.Name == ParentKeyAspectName))
                return false;

            return base.ShouldCreateColumn(property);
        }





        protected override void HandleListChangedItemChanged(ListChangedEventArgs e) {





            if (e.PropertyDescriptor != null && 
                (e.PropertyDescriptor.Name == KeyAspectName ||
                 e.PropertyDescriptor.Name == ParentKeyAspectName))
                InitializeDataSource();
            else
                base.HandleListChangedItemChanged(e);
        }





        protected override void ChangePosition(int index) {







            object model = CurrencyManager.List[index];
            object parent = CalculateParent(model);
            while (parent != null && !TreeListView.IsExpanded(parent)) {
                TreeListView.Expand(parent);
                parent = CalculateParent(parent);
            }

            base.ChangePosition(index);
        }

        private IEnumerable CalculateRoots() {
            foreach (object x in CurrencyManager.List) {
                object parentKey = GetParentValue(x);
                if (Equals(RootKeyValue, parentKey))
                    yield return x;
            }
        }

        private bool CalculateHasChildren(object model) {
            object keyValue = GetKeyValue(model);
            if (keyValue == null)
                return false;

            foreach (object x in CurrencyManager.List) {
                object parentKey = GetParentValue(x);
                if (Equals(keyValue, parentKey))
                    return true;
            }
            return false;
        }

        private IEnumerable CalculateChildren(object model) {
            object keyValue = GetKeyValue(model);
            if (keyValue != null) {
                foreach (object x in CurrencyManager.List) {
                    object parentKey = GetParentValue(x);
                    if (Equals(keyValue, parentKey))
                        yield return x;
                }
            }
        }

        private object CalculateParent(object model) {
            object parentValue = GetParentValue(model);
            if (parentValue == null) 
                return null;

            foreach (object x in CurrencyManager.List) {
                object key = GetKeyValue(x);
                if (Equals(parentValue, key))
                    return x;
            }
            return null;
        }

        private object GetKeyValue(object model) {
            return keyMunger == null ? null : keyMunger.GetValue(model);
        }

        private object GetParentValue(object model) {
            return parentKeyMunger == null ? null : parentKeyMunger.GetValue(model);
        }

        #endregion

        private Munger keyMunger;
        private Munger parentKeyMunger;
    }
}