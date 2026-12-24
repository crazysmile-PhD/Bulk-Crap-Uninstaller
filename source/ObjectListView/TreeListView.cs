/*
 * TreeListView - A listview that can show a tree of objects in a column
 *
 * Author: Phillip Piper
 * Date: 23/09/2008 11:15 AM
 * 
 * Change log:
 * v2.9
 * 2015-08-02  JPP  - Fixed buy with hierarchical checkboxes where setting the checkedness of a deeply
 *                    nested object would sometimes not correctly calculate the changes in the hierarchy. SF #150.
 * 2015-06-27  JPP  - Corrected small UI glitch when focus was lost and HideSelection was false. SF #135.
 * v2.8.1
 * 2014-11-28  JPP  - Fixed issue in RefreshObject() where a model with less children than previous that could not
 *                    longer be expanded would cause an exception.
 * 2014-11-23  JPP  - Fixed an issue where collapsing a branch could leave the internal object->index map out of date.
 * v2.8
 * 2014-10-08  JPP  - Fixed an issue where pre-expanded branches would not initially expand properly
 * 2014-09-29  JPP  - Fixed issue where RefreshObject() on a root object could cause exceptions
 *                  - Fixed issue where CollapseAll() while filtering could cause exception
 * 2014-03-09  JPP  - Fixed issue where removing a branches only child and then calling RefreshObject()
 *                    could throw an exception.
 * v2.7
 * 2014-02-23  JPP  - Added Reveal() method to show a deeply nested models.
 * 2014-02-05  JPP  - Fix issue where refreshing a non-root item would collapse all expanded children of that item
 * 2014-02-01  JPP  - ClearObjects() now actually, you know, clears objects :)
 *                  - Corrected issue where Expanded event was being raised twice.
 *                  - RebuildChildren() no longer checks if CanExpand is true before rebuilding.
 * 2014-01-16  JPP  - Corrected an off-by-1 error in hit detection, which meant that clicking in the last 16 pixels
 *                    of an items label was being ignored.
 * 2013-11-20  JPP  - Moved event triggers into Collapse() and Expand() so that the events are always triggered.
 *                  - CheckedObjects now includes objects that are in a branch that is currently collapsed
 *                  - CollapseAll() and ExpandAll() now trigger cancellable events
 * 2013-09-29  JPP  - Added TreeFactory to allow the underlying Tree to be replaced by another implementation.
 * 2013-09-23  JPP  - Fixed long standing issue where RefreshObject() would not work on root objects
 *                    which overrode Equals()/GetHashCode().
 * 2013-02-23  JPP  - Added HierarchicalCheckboxes. When this is true, the checkedness of a parent
 *                    is an synopsis of the checkedness of its children. When all children are checked,
 *                    the parent is checked. When all children are unchecked, the parent is unchecked.
 *                    If some children are checked and some are not, the parent is indeterminate.
 * v2.6
 * 2012-10-25  JPP  - Circumvent annoying issue in ListView control where changing
 *                    selection would leave artifacts on the control.
 * 2012-08-10  JPP  - Don't trigger selection changed events during expands
 * 
 * v2.5.1
 * 2012-04-30  JPP  - Fixed issue where CheckedObjects would return model objects that had been filtered out.
 *                  - Allow any column to render the tree, not just column 0 (still not sure about this one)
 * v2.5.0
 * 2011-04-20  JPP  - Added ExpandedObjects property and RebuildAll() method.
 * 2011-04-09  JPP  - Added Expanding, Collapsing, Expanded and Collapsed events.
 *                    The ..ing events are cancellable. These are only fired in response
 *                    to user actions.
 * v2.4.1
 * 2010-06-15  JPP  - Fixed issue in Tree.RemoveObjects() which resulted in removed objects
 *                    being reported as still existing.
 * v2.3
 * 2009-09-01  JPP  - Fixed off-by-one error that was messing up hit detection
 * 2009-08-27  JPP  - Fixed issue when dragging a node from one place to another in the tree
 * v2.2.1
 * 2009-07-14  JPP  - Clicks to the left of the expander in tree cells are now ignored.
 * v2.2
 * 2009-05-12  JPP  - Added tree traverse operations: GetParent and GetChildren.
 *                  - Added DiscardAllState() to completely reset the TreeListView.
 * 2009-05-10  JPP  - Removed all unsafe code
 * 2009-05-09  JPP  - Fixed issue where any command (Expand/Collapse/Refresh) on a model
 *                    object that was once visible but that is currently in a collapsed branch
 *                    would cause the control to crash.
 * 2009-05-07  JPP  - Fixed issue where RefreshObjects() would fail when none of the given
 *                    objects were present/visible.
 * 2009-04-20  JPP  - Fixed issue where calling Expand() on an already expanded branch confused
 *                    the display of the children (SF#2499313)
 * 2009-03-06  JPP  - Calculate edit rectangle on column 0 more accurately
 * v2.1
 * 2009-02-24  JPP  - All commands now work when the list is empty (SF #2631054)
 *                  - TreeListViews can now be printed with ListViewPrinter
 * 2009-01-27  JPP  - Changed to use new Renderer and HitTest scheme
 * 2009-01-22  JPP  - Added RevealAfterExpand property. If this is true (the default),
 *                    after expanding a branch, the control scrolls to reveal as much of the
 *                    expanded branch as possible.
 * 2009-01-13  JPP  - Changed TreeRenderer to work with visual styles are disabled
 * v2.0.1
 * 2009-01-07  JPP  - Made all public and protected methods virtual 
 *                  - Changed some classes from 'internal' to 'protected' so that they
 *                    can be accessed by subclasses of TreeListView.
 * 2008-12-22  JPP  - Added UseWaitCursorWhenExpanding property
 *                  - Made TreeRenderer public so that it can be subclassed
 *                  - Added LinePen property to TreeRenderer to allow the connection drawing 
 *                    pen to be changed 
 *                  - Fixed some rendering issues where the text highlight rect was miscalculated
 *                  - Fixed connection line problem when there is only a single root
 * v2.0
 * 2008-12-10  JPP  - Expand/collapse with mouse now works when there is no SmallImageList.
 * 2008-12-01  JPP  - Search-by-typing now works.
 * 2008-11-26  JPP  - Corrected calculation of expand/collapse icon (SF#2338819)
 *                  - Fixed ugliness with dotted lines in renderer (SF#2332889)
 *                  - Fixed problem with custom selection colors (SF#2338805)
 * 2008-11-19  JPP  - Expand/collapse now preserve the selection -- more or less :)
 *                  - Overrode RefreshObjects() to rebuild the given objects and their children
 * 2008-11-05  JPP  - Added ExpandAll() and CollapseAll() commands
 *                  - CanExpand is no longer cached
 *                  - Renamed InitialBranches to RootModels since it deals with model objects
 * 2008-09-23  JPP  Initial version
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
using System.ComponentModel;
using System.Diagnostics;
using System.Windows.Forms;

namespace BrightIdeasSoftware
{















































    public partial class TreeListView : VirtualObjectListView
    {



        public TreeListView() {
            OwnerDraw = true;
            View = View.Details;
            CheckedObjectsMustStillExistInList = false;

// ReSharper disable DoNotCallOverridableMethodsInConstructor
            RegenerateTree();
            TreeColumnRenderer = new TreeRenderer();
// ReSharper restore DoNotCallOverridableMethodsInConstructor

            // This improves hit detection even if we don't have any state image
            SmallImageList = new ImageList();

        }


















        [Browsable(false),
        DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual CanExpandGetterDelegate CanExpandGetter {
            get { return TreeModel.CanExpandGetter; }
            set { TreeModel.CanExpandGetter = value; }
        }




        [Browsable(false)]
        public override bool CanShowGroups {
            get {
                return false;
            }
        }














        [Browsable(false),
        DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual ChildrenGetterDelegate ChildrenGetter {
            get { return TreeModel.ChildrenGetter; }
            set { TreeModel.ChildrenGetter = value; }
        }






        [Browsable(false),
        DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public ParentGetterDelegate ParentGetter {
            get { return parentGetter; }
            set { parentGetter = value; }
        }
        private ParentGetterDelegate parentGetter;























        public override IList CheckedObjects {
            get {
                return base.CheckedObjects;
            }
            set {
                ArrayList objectsToRecalculate = new ArrayList(CheckedObjects);
                if (value != null)
                    objectsToRecalculate.AddRange(value);

                base.CheckedObjects = value;

                if (HierarchicalCheckboxes)
                    RecalculateHierarchicalCheckBoxGraph(objectsToRecalculate);
            }
        }











        [Browsable(false),
        DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public IEnumerable ExpandedObjects {
            get {
                return TreeModel.mapObjectToExpanded.Keys;
            }
            set {
                TreeModel.mapObjectToExpanded.Clear();
                if (value != null) {
                    foreach (object x in value)
                        TreeModel.SetModelExpanded(x, true);
                }
            }
        }





        [Browsable(false),
        DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public override IListFilter ListFilter {
            get { return null; }
            set {
                Debug.Assert(value == null, "TreeListView do not support ListFilters");
            }
        }















        [Category("ObjectListView"),
         Description("Show hierarchical checkboxes be enabled?"),
         DefaultValue(false)]
        public virtual bool HierarchicalCheckboxes {
            get { return hierarchicalCheckboxes; }
            set {
                if (hierarchicalCheckboxes == value)
                    return;

                hierarchicalCheckboxes = value;
                CheckBoxes = value;
                if (value)
                    TriStateCheckBoxes = false;
            }
        }
        private bool hierarchicalCheckboxes;




        [Browsable(false),
        DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public override IEnumerable Objects {
            get { return Roots; }
            set { Roots = value; }
        }





        [Browsable(false),
        DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public override IEnumerable ObjectsForClustering {
            get {
                for (int i = 0; i < TreeModel.GetObjectCount(); i++)
                    yield return TreeModel.GetNthObject(i);
            }
        }





        [Category("ObjectListView"),
         Description("Should the parent of an expand subtree be scrolled to the top revealing the children?"),
         DefaultValue(true)]
        public bool RevealAfterExpand {
            get { return revealAfterExpand; }
            set { revealAfterExpand = value; }
        }
        private bool revealAfterExpand = true;






        [Browsable(false),
        DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual IEnumerable Roots {
            get { return TreeModel.RootObjects; }
            set {
                TreeColumnRenderer = TreeColumnRenderer;
                TreeModel.RootObjects = value ?? new ArrayList();
                UpdateVirtualListSize();
            }
        }





        protected virtual void EnsureTreeRendererPresent(TreeRenderer renderer) {
            if (Columns.Count == 0) 
                return;

            foreach (OLVColumn col in Columns) {
                if (col.Renderer is TreeRenderer) {
                    col.Renderer = renderer;
                    return;
                }
            }


            OLVColumn columnZero = GetColumn(0);
            columnZero.Renderer = renderer;
            columnZero.WordWrap = columnZero.WordWrap;
        }








        [Browsable(false),
        DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual TreeRenderer TreeColumnRenderer {
            get { return treeRenderer ?? (treeRenderer = new TreeRenderer()); }
            set {
                treeRenderer = value ?? new TreeRenderer();
                EnsureTreeRendererPresent(treeRenderer);
            }
        }
        private TreeRenderer treeRenderer;











        [Browsable(false),
        DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public TreeFactoryDelegate TreeFactory {
            get { return treeFactory; }
            set { treeFactory = value; }
        }
        private TreeFactoryDelegate treeFactory;







        [Category("ObjectListView"),
        Description("Should a wait cursor be shown when a branch is being expanded?"),
        DefaultValue(true)]
        public virtual bool UseWaitCursorWhenExpanding {
            get { return useWaitCursorWhenExpanding; }
            set { useWaitCursorWhenExpanding = value; }
        }
        private bool useWaitCursorWhenExpanding = true;







        [Browsable(false),
        DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Tree TreeModel {
            get { return treeModel; }
            protected set { treeModel = value; } 
        }
        private Tree treeModel;









        public virtual bool IsExpanded(Object model) {
            Branch br = TreeModel.GetBranch(model);
            return (br != null && br.IsExpanded);
        }








        public virtual void Collapse(Object model) {
            if (GetItemCount() == 0)
                return;
            
            OLVListItem item = ModelToItem(model);
            TreeBranchCollapsingEventArgs args = new TreeBranchCollapsingEventArgs(model, item);
            OnCollapsing(args);
            if (args.Canceled)
                return;

            IList selection = SelectedObjects;
            int index = TreeModel.Collapse(model);
            if (index >= 0) {
                UpdateVirtualListSize();
                SelectedObjects = selection;
                if (index < GetItemCount())
                    RedrawItems(index, GetItemCount() - 1, true);
                OnCollapsed(new TreeBranchCollapsedEventArgs(model, item));
            }
        }




        public virtual void CollapseAll() {
            if (GetItemCount() == 0)
                return;

            TreeBranchCollapsingEventArgs args = new TreeBranchCollapsingEventArgs(null, null);
            OnCollapsing(args);
            if (args.Canceled)
                return;

            IList selection = SelectedObjects;
            int index = TreeModel.CollapseAll();
            if (index >= 0) {
                UpdateVirtualListSize();
                SelectedObjects = selection;
                if (index < GetItemCount())
                    RedrawItems(index, GetItemCount() - 1, true);
                OnCollapsed(new TreeBranchCollapsedEventArgs(null, null));
            }
        }





        public override void ClearObjects() {
            if (InvokeRequired)
                Invoke(new MethodInvoker(ClearObjects));
            else {
                Roots = null;
                DiscardAllState();
            }
        }




        public virtual void DiscardAllState() {
            CheckStateMap.Clear();
            RebuildAll(false);
        }





        public virtual void Expand(Object model) {
            if (GetItemCount() == 0)
                return;


            OLVListItem item = ModelToItem(model);
            TreeBranchExpandingEventArgs args = new TreeBranchExpandingEventArgs(model, item);
            OnExpanding(args);
            if (args.Canceled)
                return;


            IList selection = SelectedObjects;


            int index = TreeModel.Expand(model);
            if (index < 0)
                return;


            UpdateVirtualListSize();
            using (SuspendSelectionEventsDuring())
                SelectedObjects = selection;


            RedrawItems(index, GetItemCount() - 1, true);

            OnExpanded(new TreeBranchExpandedEventArgs(model, item));

            if (RevealAfterExpand && index > 0) {

                BeginUpdate();
                try {
                    int countPerPage = NativeMethods.GetCountPerPage(this);
                    int descedentCount = TreeModel.GetVisibleDescendentCount(model);



                    if (descedentCount < countPerPage) {
                        EnsureVisible(index + descedentCount);
                    } else {
                        TopItemIndex = index;
                    }
                }
                finally {
                    EndUpdate();
                }
            }
        }





        public virtual void ExpandAll() {
            if (GetItemCount() == 0)
                return;


            TreeBranchExpandingEventArgs args = new TreeBranchExpandingEventArgs(null, null);
            OnExpanding(args);
            if (args.Canceled)
                return;

            IList selection = SelectedObjects;
            int index = TreeModel.ExpandAll();
            if (index < 0) 
                return;

            UpdateVirtualListSize();
            using (SuspendSelectionEventsDuring())
                SelectedObjects = selection;
            RedrawItems(index, GetItemCount() - 1, true);
            OnExpanded(new TreeBranchExpandedEventArgs(null, null));
        }





        public virtual void RebuildAll(bool preserveState) {
            int previousTopItemIndex = preserveState ? TopItemIndex : -1;

            RebuildAll(
                preserveState ? SelectedObjects : null,
                preserveState ? ExpandedObjects : null,
                preserveState ? CheckedObjects : null);

            if (preserveState)
                TopItemIndex = previousTopItemIndex;
        }







        protected virtual void RebuildAll(IList selected, IEnumerable expanded, IList checkedObjects) {

            IEnumerable roots = Roots;
            CanExpandGetterDelegate canExpand = CanExpandGetter;
            ChildrenGetterDelegate childrenGetter = ChildrenGetter;

            try {
                BeginUpdate();


                RegenerateTree();


                CanExpandGetter = canExpand;
                ChildrenGetter = childrenGetter;
                if (expanded != null)
                    ExpandedObjects = expanded;
                Roots = roots;
                if (selected != null)
                    SelectedObjects = selected;
                if (checkedObjects != null)
                    CheckedObjects = checkedObjects;
            }
            finally {
                EndUpdate();
            }
        }








        public virtual void Reveal(object modelToReveal, bool selectAfterReveal) {

            ArrayList ancestors = new ArrayList();
            foreach (object ancestor in GetAncestors(modelToReveal))
                ancestors.Add(ancestor);


            ancestors.Reverse();
            try {
                BeginUpdate();
                foreach (object ancestor in ancestors)
                    Expand(ancestor);
                EnsureModelVisible(modelToReveal);
                if (selectAfterReveal)
                    SelectObject(modelToReveal, true);
            }
            finally {
                EndUpdate();
            }
        }




        public override void RefreshObjects(IList modelObjects) {
            if (InvokeRequired) {
                Invoke((MethodInvoker) delegate { RefreshObjects(modelObjects); });
                return;
            }

            if (GetItemCount() == 0)
                return;


            IList selection = SelectedObjects;



            ArrayList updatedRoots = new ArrayList();
            Hashtable modelsAndParents = new Hashtable();
            foreach (Object model in modelObjects) {
                if (model == null)
                    continue;
                modelsAndParents[model] = true;
                object parent = GetParent(model);
                if (parent == null) {
                    updatedRoots.Add(model);
                } else {
                    modelsAndParents[parent] = true;
                }
            }


            if (updatedRoots.Count > 0) {
                ArrayList newRoots = EnumerableToArray(Roots, false);
                bool changed = false;
                foreach (Object model in updatedRoots) {
                    int index = newRoots.IndexOf(model);
                    if (index >= 0 && !ReferenceEquals(newRoots[index], model)) {
                        newRoots[index] = model;
                        changed = true;
                    }
                }
                if (changed)
                    Roots = newRoots;
            }


            int firstChange = Int32.MaxValue;
            foreach (Object model in modelsAndParents.Keys) {
                if (model != null) {
                    int index = TreeModel.RebuildChildren(model);
                    if (index >= 0)
                        firstChange = Math.Min(firstChange, index);
                }
            }


            if (firstChange >= GetItemCount())
                return;

            ClearCachedInfo();
            UpdateVirtualListSize();
            SelectedObjects = selection;


            RedrawItems(firstChange, GetItemCount() - 1, true);
        }










        protected override bool SetObjectCheckedness(object modelObject, CheckState state) {



            if (!base.SetObjectCheckedness(modelObject, state))
                return false;

            if (!HierarchicalCheckboxes)
                return true;



            CheckState? checkedness = GetCheckState(modelObject);
            if (!checkedness.HasValue || checkedness.Value == CheckState.Indeterminate)
                return true;

            foreach (object child in GetChildrenWithoutExpanding(modelObject)) {
                SetObjectCheckedness(child, checkedness.Value);
            }

            ArrayList args = new ArrayList();
            args.Add(modelObject);
            RecalculateHierarchicalCheckBoxGraph(args);

            return true;
        }


        private IEnumerable GetChildrenWithoutExpanding(Object model) {
            Branch br = TreeModel.GetBranch(model);
            if (br == null || !br.CanExpand)
                return new ArrayList();

            return br.Children;
        }





        public virtual void ToggleExpansion(Object model) {
            if (IsExpanded(model)) 
                Collapse(model);
            else 
                Expand(model);
            }









        public virtual bool CanExpand(Object model) {
            Branch br = TreeModel.GetBranch(model);
            return (br != null && br.CanExpand);
        }







        public virtual Object GetParent(Object model) {
            Branch br = TreeModel.GetBranch(model);
            return br == null || br.ParentBranch == null ? null : br.ParentBranch.Model;
        }




















        public virtual IEnumerable GetChildren(Object model) {
            Branch br = TreeModel.GetBranch(model);
            if (br == null || !br.CanExpand)
                return new ArrayList();
            
            br.FetchChildren();

            return br.Children;
        }









        public delegate bool CanExpandGetterDelegate(Object model);






        public delegate IEnumerable ChildrenGetterDelegate(Object model);






        public delegate Object ParentGetterDelegate(Object model);






        public delegate Tree TreeFactoryDelegate(TreeListView view);


        #region Implementation






        protected override bool ProcessLButtonDown(OlvListViewHitTestInfo hti) {

            if (hti.HitTestLocation == HitTestLocation.ExpandButton) {
                PossibleFinishCellEditing();
                ToggleExpansion(hti.RowObject);
                return true;
            }

            return base.ProcessLButtonDown(hti);
        }







        public override OLVListItem MakeListViewItem(int itemIndex) {
            OLVListItem olvItem = base.MakeListViewItem(itemIndex);
            Branch br = TreeModel.GetBranch(olvItem.RowObject);
            if (br != null)
                olvItem.IndentCount = br.Level;
            return olvItem;
        }




        protected virtual void RegenerateTree() {
            TreeModel = TreeFactory == null ? new Tree(this) : TreeFactory(this);
            Trace.Assert(TreeModel != null);
            VirtualListDataSource = TreeModel;
        }







        protected virtual void RecalculateHierarchicalCheckBoxGraph(IList toCheck) {
            if (toCheck == null || toCheck.Count == 0)
                return;


            if (isRecalculatingHierarchicalCheckBox)
                return;

            try {
                isRecalculatingHierarchicalCheckBox = true;
                foreach (object ancestor in CalculateDistinctAncestors(toCheck))
                    RecalculateSingleHierarchicalCheckBox(ancestor);
            }
            finally {
                isRecalculatingHierarchicalCheckBox = false;
            }

        }
        private bool isRecalculatingHierarchicalCheckBox;






        protected virtual void RecalculateSingleHierarchicalCheckBox(object modelObject) {

            if (modelObject == null)
                return;


            if (!CanExpandUncached(modelObject))
                return;


            CheckState? aggregate = null;
            foreach (object child in GetChildrenUncached(modelObject)) {
                CheckState? checkedness = GetCheckState(child);
                if (!checkedness.HasValue)
                    continue;

                if (aggregate.HasValue) {
                    if (aggregate.Value != checkedness.Value) {
                        aggregate = CheckState.Indeterminate;
                        break;
                    }
                } else
                    aggregate = checkedness;
            }

            base.SetObjectCheckedness(modelObject, aggregate ?? CheckState.Indeterminate);
        }

        private bool CanExpandUncached(object model) {
            return CanExpandGetter != null && model != null && CanExpandGetter(model);
        }

        private IEnumerable GetChildrenUncached(object model) {
            return ChildrenGetter != null && model != null ? ChildrenGetter(model) : new ArrayList();
        }








        protected virtual IEnumerable CalculateDistinctAncestors(IList toCheck) {

            if (toCheck.Count == 1) {
                foreach (object ancestor in GetAncestors(toCheck[0])) {
                    yield return ancestor;
                }
            } else {











                ArrayList allAncestors = new ArrayList();
                foreach (object child in toCheck) {
                    foreach (object ancestor in GetAncestors(child)) {
                        allAncestors.Add(ancestor);
                    }
                }




                allAncestors.Reverse();



                ArrayList uniqueAncestors = new ArrayList();
                Dictionary<object, bool> alreadySeen = new Dictionary<object, bool>();
                foreach (object ancestor in allAncestors) {
                    if (!alreadySeen.ContainsKey(ancestor)) {
                        alreadySeen[ancestor] = true;
                        uniqueAncestors.Add(ancestor);
                    }
                }



                uniqueAncestors.Reverse();
                foreach (object x in uniqueAncestors)
                    yield return x;
            }
        }












        protected virtual IEnumerable GetAncestors(object model) {
            ParentGetterDelegate parentGetterDelegate = ParentGetter ?? GetParent;

            object parent = parentGetterDelegate(model);
            while (parent != null) {
                yield return parent;
                parent = parentGetterDelegate(parent);
            }
        }

        #endregion


        #region Event handlers






        protected override void HandleApplicationIdle(object sender, EventArgs e) {
            base.HandleApplicationIdle(sender, e);












            Invalidate();
        }






        protected override bool IsInputKey(Keys keyData) {

            Keys key = keyData & Keys.KeyCode;
            if (key == Keys.Left || key == Keys.Right) 
                return true;
            
            return base.IsInputKey(keyData);
        }





        protected override void OnLostFocus(EventArgs e)
        {







            Invalidate();
        }






        protected override void OnKeyDown(KeyEventArgs e) {
            if (FocusedItem is not OLVListItem focused) {
                base.OnKeyDown(e);
                return;
            }

            Object modelObject = focused.RowObject;
            Branch br = TreeModel.GetBranch(modelObject);

            switch (e.KeyCode) {
                case Keys.Left:


                    if (br.IsExpanded)
                        Collapse(modelObject);
                    else {
                        if (br.ParentBranch != null && br.ParentBranch.Model != null)
                            SelectObject(br.ParentBranch.Model, true);
                    }
                    e.Handled = true;
                    break;

                case Keys.Right:


                    if (br.IsExpanded) {
                        List<Branch> filtered = br.FilteredChildBranches;
                        if (filtered.Count > 0)
                            SelectObject(filtered[0].Model, true);
                    } else {
                        if (br.CanExpand)
                            Expand(modelObject);
                    }
                    e.Handled = true;
                    break;
            }

            base.OnKeyDown(e);
        }

        #endregion










        public class Tree : IVirtualListDataSource, IFilterableDataSource
        {




            public Tree(TreeListView treeView) {
                this.treeView = treeView;
                trunk = new Branch(null, this, null);
                trunk.IsExpanded = true;
            }







            public CanExpandGetterDelegate CanExpandGetter {
                get { return canExpandGetter; }
                set { canExpandGetter = value; }
            }
            private CanExpandGetterDelegate canExpandGetter;






            public ChildrenGetterDelegate ChildrenGetter {
                get { return childrenGetter; }
                set { childrenGetter = value; }
            }
            private ChildrenGetterDelegate childrenGetter;





            public IEnumerable RootObjects {
                get { return trunk.Children; }
                set {
                    trunk.Children = value;
                    foreach (Branch br in trunk.ChildBranches)
                        br.RefreshChildren();
                    RebuildList();
                }
            }




            public TreeListView TreeView {
                get { return treeView; }
            }










            public virtual int Collapse(Object model) {
                Branch br = GetBranch(model);
                if (br == null || !br.IsExpanded)
                    return -1;


                if (!br.Visible) {
                    br.Collapse();
                    return -1;
                }

                int count = br.NumberVisibleDescendents;
                br.Collapse();


                int index = GetObjectIndex(model);
                objectList.RemoveRange(index + 1, count);
                RebuildObjectMap(0);
                return index;
            }





            public virtual int CollapseAll() {
                trunk.CollapseAll();
                RebuildList();
                return 0;
            }










            public virtual int Expand(Object model) {
                Branch br = GetBranch(model);
                if (br == null || !br.CanExpand || br.IsExpanded)
                    return -1;


                br.Expand();
                if (!br.Visible)
                {
                    return -1;
                }

                int index = GetObjectIndex(model);
                InsertChildren(br, index + 1);
                return index;
            }





            public virtual int ExpandAll() {
                trunk.ExpandAll();
                Sort(lastSortColumn, lastSortOrder);
                return 0;
            }







            public virtual Branch GetBranch(object model) {
                if (model == null)
                    return null;

                Branch br;
                mapObjectToBranch.TryGetValue(model, out br);
                return br;
            }






            public virtual int GetVisibleDescendentCount(object model)
            {
                Branch br = GetBranch(model);
                return br == null || !br.IsExpanded ? 0 : br.NumberVisibleDescendents;
            }






            public virtual int RebuildChildren(Object model) {
                Branch br = GetBranch(model);
                if (br == null || !br.Visible)
                    return -1;

                int count = br.NumberVisibleDescendents;


                int index = GetObjectIndex(model);
                if (count > 0)
                    objectList.RemoveRange(index + 1, count);



                    br.RefreshChildren();


                if (br.CanExpand && br.IsExpanded)
                    InsertChildren(br, index + 1);
                else
                    RebuildObjectMap(index);

                return index;
            }









            internal bool IsModelExpanded(object model) {

                if (model == null)
                    return true;
                bool isExpanded;
                mapObjectToExpanded.TryGetValue(model, out isExpanded);
                return isExpanded;
            }






            internal void SetModelExpanded(object model, bool isExpanded) {
                if (model == null) return;

                if (isExpanded)
                    mapObjectToExpanded[model] = true;
                else
                    mapObjectToExpanded.Remove(model);
            }






            protected virtual void InsertChildren(Branch br, int index) {

                br.Expand();
                br.Sort(GetBranchComparer());


                objectList.InsertRange(index, br.Flatten());
                RebuildObjectMap(index);
            }




            protected virtual void RebuildList() {
                objectList = ArrayList.Adapter(trunk.Flatten());
                List<Branch> filtered = trunk.FilteredChildBranches;
                if (filtered.Count > 0) {
                    filtered[0].IsFirstBranch = true;
                    filtered[0].IsOnlyBranch = (filtered.Count == 1);
                }
                RebuildObjectMap(0);
            }






            protected virtual void RebuildObjectMap(int startIndex) {
                if (startIndex == 0)
                    mapObjectToIndex.Clear();
                for (int i = startIndex; i < objectList.Count; i++)
                    mapObjectToIndex[objectList[i]] = i;
            }







            internal Branch MakeBranch(Branch parent, object model) {
                Branch br = new Branch(parent, this, model);


                mapObjectToBranch[model] = br;
                return br;
            }



            #region IVirtualListDataSource Members






            public virtual object GetNthObject(int n) {
                return objectList[n];
            }





            public virtual int GetObjectCount() {
                return trunk.NumberVisibleDescendents;
            }






            public virtual int GetObjectIndex(object model)
            {
                int index;
                if (model != null && mapObjectToIndex.TryGetValue(model, out index))
                    return index;

                return -1;
            }






            public virtual void PrepareCache(int first, int last) {
            }









            public virtual int SearchText(string value, int first, int last, OLVColumn column) {
                return AbstractVirtualListDataSource.DefaultSearchText(value, first, last, column, this);
            }






            public virtual void Sort(OLVColumn column, SortOrder order) {
                lastSortColumn = column;
                lastSortOrder = order;





                foreach (Branch b in trunk.ChildBranches)
                    b.IsFirstBranch = false;

                trunk.Sort(GetBranchComparer());
                RebuildList();
            }





            protected virtual BranchComparer GetBranchComparer() {
                if (lastSortColumn == null)
                    return null;
                
                return new BranchComparer(new ModelObjectComparer(
                    lastSortColumn, 
                    lastSortOrder,
                    treeView.SecondarySortColumn ?? treeView.GetColumn(0), 
                    treeView.SecondarySortColumn == null ? lastSortOrder : treeView.SecondarySortOrder));
            }





            public virtual void AddObjects(ICollection modelObjects) {
                ArrayList newRoots = EnumerableToArray(treeView.Roots, true);
                foreach (Object x in modelObjects)
                    newRoots.Add(x);
                SetObjects(newRoots);
            }






            public void InsertObjects(int index, ICollection modelObjects) {
                throw new NotImplementedException();
            }






            public virtual void RemoveObjects(ICollection modelObjects) {
                ArrayList newRoots = new ArrayList();
                foreach (Object x in treeView.Roots)
                    newRoots.Add(x);
                foreach (Object x in modelObjects) {
                    newRoots.Remove(x);
                    mapObjectToIndex.Remove(x);
                }
                SetObjects(newRoots);
            }





            public virtual void SetObjects(IEnumerable collection) {

                treeView.Roots = collection;
            }






            public void UpdateObject(int index, object modelObject) {
                ArrayList newRoots = EnumerableToArray(treeView.Roots, false);
                if (index < newRoots.Count)
                    newRoots[index] = modelObject;
                SetObjects(newRoots);
            }

            #endregion

            #region IFilterableDataSource Members






            public void ApplyFilters(IModelFilter mFilter, IListFilter lFilter) {
                modelFilter = mFilter;
                listFilter = lFilter;
                RebuildList();
            }




            internal bool IsFiltering {
                get {
                    return treeView.UseFiltering && (modelFilter != null || listFilter != null);
                }
            }






            internal bool IncludeModel(object model) {
                if (!treeView.UseFiltering)
                    return true;

                if (modelFilter == null)
                    return true;

                return modelFilter.Filter(model);
            }

            #endregion




            private OLVColumn lastSortColumn;
            private SortOrder lastSortOrder;
            private readonly Dictionary<Object, Branch> mapObjectToBranch = new();
// ReSharper disable once InconsistentNaming
            internal Dictionary<Object, bool> mapObjectToExpanded = new();
            private readonly Dictionary<Object, int> mapObjectToIndex = new();
            private ArrayList objectList = new();
            private readonly TreeListView treeView;
            private readonly Branch trunk;

            /// <summary>
            /// 
            /// </summary>
// ReSharper disable once InconsistentNaming
            protected IModelFilter modelFilter;
            /// <summary>
            /// 
            /// </summary>
// ReSharper disable once InconsistentNaming
            protected IListFilter listFilter;
        }




        public class Branch
        {



            [Flags]
            public enum BranchFlags
            {



                FirstBranch = 1,




                LastChild = 2,




                OnlyBranch = 4
            }

            #region Life and death







            public Branch(Branch parent, Tree tree, Object model) {
                ParentBranch = parent;
                Tree = tree;
                Model = model;
            }

            #endregion

            #region Public properties







            public virtual IList<Branch> Ancestors {
                get {
                    List<Branch> ancestors = new List<Branch>();
                    if (ParentBranch != null)
                        ParentBranch.PushAncestors(ancestors);
                    return ancestors;
                }
            }

            private void PushAncestors(IList<Branch> list) {

                if (ParentBranch != null) {
                    ParentBranch.PushAncestors(list);
                    list.Add(this);
                }
            }




            public virtual bool CanExpand {
                get {
                    if (Tree.CanExpandGetter == null || Model == null)
                        return false;
                    
                    return Tree.CanExpandGetter(Model);
                }
            }




            public List<Branch> ChildBranches {
                get { return childBranches; }
                set { childBranches = value; }
            }
            private List<Branch> childBranches = new();




            public virtual IEnumerable Children {
                get {
                    ArrayList children = new ArrayList();
                    foreach (Branch x in ChildBranches)
                        children.Add(x.Model);
                    return children;
                }
                set {
                    ChildBranches.Clear();

                    TreeListView treeListView = Tree.TreeView;
                    CheckState? checkedness = null;
                    if (treeListView != null && treeListView.HierarchicalCheckboxes)
                        checkedness = treeListView.GetCheckState(Model);
                    foreach (Object x in value) {
                        AddChild(x);



                        if (checkedness.HasValue && checkedness.Value == CheckState.Checked)
                            treeListView.SetObjectCheckedness(x, checkedness.Value);
                    }
                }
            }

            private void AddChild(object childModel) {
                Branch br = Tree.GetBranch(childModel);
                if (br == null)
                    br = Tree.MakeBranch(this, childModel);
                else {
                    br.ParentBranch = this;
                    br.Model = childModel;
                    br.ClearCachedInfo();
                }
                ChildBranches.Add(br);
            }




            public List<Branch> FilteredChildBranches {
                get {
                    if (!IsExpanded)
                        return new List<Branch>();

                    if (!Tree.IsFiltering)
                        return ChildBranches;

                    List<Branch> filtered = new List<Branch>();
                    foreach (Branch b in ChildBranches) {
                        if (Tree.IncludeModel(b.Model))
                            filtered.Add(b);
                        else {

                            if (b.FilteredChildBranches.Count > 0)
                                filtered.Add(b);
                        }
                    }
                    return filtered;
                }
            }




            public bool IsExpanded {
                get { return Tree.IsModelExpanded(Model); }
                set { Tree.SetModelExpanded(Model, value); }
            }




            public virtual bool IsFirstBranch {
                get {
                    return ((flags & BranchFlags.FirstBranch) != 0);
                }
                set {
                    if (value)
                        flags |= BranchFlags.FirstBranch;
                    else
                        flags &= ~BranchFlags.FirstBranch;
                }
            }




            public virtual bool IsLastChild {
                get {
                    return ((flags & BranchFlags.LastChild) != 0);
                }
                set {
                    if (value)
                        flags |= BranchFlags.LastChild;
                    else
                        flags &= ~BranchFlags.LastChild;
                }
            }




            public virtual bool IsOnlyBranch {
                get {
                    return ((flags & BranchFlags.OnlyBranch) != 0);
                }
                set {
                    if (value)
                        flags |= BranchFlags.OnlyBranch;
                    else
                        flags &= ~BranchFlags.OnlyBranch;
                }
            }




            public int Level {
                get {
                    if (ParentBranch == null)
                        return 0;
                    
                    return ParentBranch.Level + 1;
                }
            }




            public Object Model {
                get { return model; }
                set { model = value; }
            }
            private Object model;





            public virtual int NumberVisibleDescendents {
                get {
                    if (!IsExpanded)
                        return 0;

                    List<Branch> filtered = FilteredChildBranches;
                    int count = filtered.Count;
                    foreach (Branch br in filtered)
                        count += br.NumberVisibleDescendents;
                    return count;
                }
            }




            public Branch ParentBranch {
                get { return parentBranch; }
                set { parentBranch = value; }
            }
            private Branch parentBranch;




            public Tree Tree {
                get { return tree; }
                set { tree = value; }
            }
            private Tree tree;






            public virtual bool Visible {
                get {
                    if (ParentBranch == null)
                        return true;
                    
                    return ParentBranch.IsExpanded && ParentBranch.Visible;
                }
            }

            #endregion

            #region Commands







            public virtual void ClearCachedInfo() {
                Children = new ArrayList();
                alreadyHasChildren = false;
            }




            public virtual void Collapse() {
                IsExpanded = false;
            }




            public virtual void Expand() {
                if (CanExpand) {
                    IsExpanded = true;
                    FetchChildren();
                }
            }




            public virtual void ExpandAll() {
                Expand();
                foreach (Branch br in ChildBranches) {
                    if (br.CanExpand)
                        br.ExpandAll();
                }
            }





            public virtual void CollapseAll()
            {
                Collapse();
                foreach (Branch br in ChildBranches) {
                    if (br.IsExpanded)
                        br.CollapseAll();
                }
            }





            public virtual void FetchChildren() {
                if (alreadyHasChildren)
                    return;

                alreadyHasChildren = true;

                if (Tree.ChildrenGetter == null)
                    return;

                Cursor previous = Cursor.Current;
                try {
                    if (Tree.TreeView.UseWaitCursorWhenExpanding)
                        Cursor.Current = Cursors.WaitCursor;
                    Children = Tree.ChildrenGetter(Model);
                }
                finally {
                    Cursor.Current = previous;
                }
            }





            public virtual IList Flatten() {
                ArrayList flatList = new ArrayList();
                if (IsExpanded)
                    FlattenOnto(flatList);
                return flatList;
            }






            public virtual void FlattenOnto(IList flatList) {
                Branch lastBranch = null;
                foreach (Branch br in FilteredChildBranches) {
                    lastBranch = br;
                    br.IsLastChild = false;
                    flatList.Add(br.Model);
                    if (br.IsExpanded) {
                        br.FetchChildren();
                        br.FlattenOnto(flatList);
                    }
                }
                if (lastBranch != null)
                    lastBranch.IsLastChild = true;
            }




            public virtual void RefreshChildren() {
                


                ClearCachedInfo();

                if (!IsExpanded || !CanExpand) 
                    return;

                FetchChildren();
                foreach (Branch br in ChildBranches)
                    br.RefreshChildren();
            }






            public virtual void Sort(BranchComparer comparer) {
                if (ChildBranches.Count == 0)
                    return;

                if (comparer != null)
                    ChildBranches.Sort(comparer);

                foreach (Branch br in ChildBranches)
                    br.Sort(comparer);
            }

            #endregion





            private bool alreadyHasChildren;
            private BranchFlags flags;
        }




        public class BranchComparer : IComparer<Branch>
        {




            public BranchComparer(IComparer actualComparer) {
                this.actualComparer = actualComparer;
            }







            public int Compare(Branch x, Branch y) {
                return actualComparer.Compare(x.Model, y.Model);
            }

            private readonly IComparer actualComparer;
        }

    }
}
