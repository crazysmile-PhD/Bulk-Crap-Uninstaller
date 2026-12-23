/*
 * OLVListItem - A row in an ObjectListView
 *
 * Author: Phillip Piper
 * Date: 31-March-2011 5:53 pm
 *
 * Change log:
 * 2015-08-22  JPP  - Added OLVListItem.SelectedBackColor and SelectedForeColor
 * 2015-06-09  JPP  - Added HasAnyHyperlinks property
 * v2.8
 * 2014-09-27  JPP  - Remove faulty caching of CheckState
 * 2014-05-06  JPP  - Added OLVListItem.Enabled flag
 * vOld
 * 2011-03-31  JPP  - Split into its own file
 * 
 * Copyright (C) 2011-2015 Phillip Piper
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
using System.Collections.Generic;
using System.Windows.Forms;
using System.Drawing;
using System.Linq;

namespace BrightIdeasSoftware {






    public class OLVListItem : ListViewItem {
        #region Constructors




        public OLVListItem(object rowObject) {
            this.rowObject = rowObject;
        }




        public OLVListItem(object rowObject, string text, Object image)
            : base(text, -1) {
            this.rowObject = rowObject;
            imageSelector = image;
        }

        #endregion.

        #region Properties




        new public Rectangle Bounds {
            get {
                try {
                    return base.Bounds;
                }
                catch (ArgumentException) {

                    return Rectangle.Empty;
                }
            }
        }





        public Rectangle? CellPadding {
            get { return cellPadding; }
            set { cellPadding = value; }
        }
        private Rectangle? cellPadding;





        public StringAlignment? CellVerticalAlignment {
            get { return cellVerticalAlignment; }
            set { cellVerticalAlignment = value; }
        }
        private StringAlignment? cellVerticalAlignment;










        new public bool Checked {
            get {
                return base.Checked;
            }
            set {
                if (Checked != value) {
                    if (value)
                        ((ObjectListView)ListView).CheckObject(RowObject);
                    else
                        ((ObjectListView)ListView).UncheckObject(RowObject);
                }
            }
        }






        public CheckState CheckState {
            get {
                switch (StateImageIndex) {
                    case 0:
                        return CheckState.Unchecked;
                    case 1:
                        return CheckState.Checked;
                    case 2:
                        return CheckState.Indeterminate;
                    default:
                        return CheckState.Unchecked;
                }
            }
            set {
                switch (value) {
                    case CheckState.Unchecked:
                        StateImageIndex = 0;
                        break;
                    case CheckState.Checked:
                        StateImageIndex = 1;
                        break;
                    case CheckState.Indeterminate:
                        StateImageIndex = 2;
                        break;
                }
            }
        }




        public bool HasDecoration {
            get {
                return decorations != null && decorations.Count > 0;
            }
        }





        public IDecoration Decoration {
            get {
                if (HasDecoration)
                    return Decorations[0];
                else
                    return null;
            }
            set {
                Decorations.Clear();
                if (value != null)
                    Decorations.Add(value);
            }
        }




        public IList<IDecoration> Decorations {
            get {
                if (decorations == null)
                    decorations = new List<IDecoration>();
                return decorations;
            }
        }
        private IList<IDecoration> decorations;




        public bool Enabled
        {
            get { return enabled; }
            internal set { enabled = value; }
        }
        private bool enabled;




        public bool HasAnyHyperlinks {
            get
            {
                return SubItems.OfType<OLVListSubItem>().Any(subItem => !string.IsNullOrEmpty(subItem.Url));
            }
        }






        public Object ImageSelector {
            get { return imageSelector; }
            set {
                imageSelector = value;
                if (value is Int32)
                    ImageIndex = (Int32)value;
                else if (value is String)
                    ImageKey = (String)value;
                else
                    ImageIndex = -1;
            }
        }
        private Object imageSelector;




        public object RowObject {
            get { return rowObject; }
            set { rowObject = value; }
        }
        private object rowObject;











        public Color? SelectedBackColor {
            get { return selectedBackColor; }
            set { selectedBackColor = value; }
        }
        private Color? selectedBackColor;











        public Color? SelectedForeColor
        {
            get { return selectedForeColor; }
            set { selectedForeColor = value; }
        }
        private Color? selectedForeColor;

        #endregion

        #region Accessing






        public virtual OLVListSubItem GetSubItem(int index) {
            if (index >= 0 && index < SubItems.Count)
                return (OLVListSubItem)SubItems[index];
            
            return null;
        }






        public virtual Rectangle GetSubItemBounds(int subItemIndex) {
            if (subItemIndex == 0) {
                Rectangle r = Bounds;
                Point sides = NativeMethods.GetScrolledColumnSides(ListView, subItemIndex);
                r.X = sides.X + 1;
                r.Width = sides.Y - sides.X;
                return r;
            }

            OLVListSubItem subItem = GetSubItem(subItemIndex);
            return subItem == null ? new Rectangle() : subItem.Bounds;
        }

        #endregion
    }
}
