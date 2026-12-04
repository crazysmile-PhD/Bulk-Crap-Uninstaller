/*
 * OLVListSubItem - A single cell in an ObjectListView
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
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using System.ComponentModel;

namespace BrightIdeasSoftware {




    [Browsable(false)]
    public class OLVListSubItem : ListViewItem.ListViewSubItem {
        #region Constructors




        public OLVListSubItem() {
        }




        public OLVListSubItem(object modelValue, string text, Object image) {
            ModelValue = modelValue;
            Text = text;
            ImageSelector = image;
        }

        #endregion

        #region Properties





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




        public object ModelValue
        {
            get { return modelValue; }
            private set { modelValue = value; }
        }
        private object modelValue;




        public bool HasDecoration {
            get {
                return decorations != null && decorations.Count > 0;
            }
        }





        public IDecoration Decoration {
            get {
                return HasDecoration ? Decorations[0] : null;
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






        public Object ImageSelector {
            get { return imageSelector; }
            set { imageSelector = value; }
        }
        private Object imageSelector;




        public string Url
        {
            get { return url; }
            set { url = value; }
        }
        private string url;




        public bool Selected
        {
            get { return selected; }
            set { selected = value; }
        }
        private bool selected;

        #endregion

        #region Implementation Properties





        internal ImageRenderer.AnimationState AnimationState;

        #endregion
    }

}
