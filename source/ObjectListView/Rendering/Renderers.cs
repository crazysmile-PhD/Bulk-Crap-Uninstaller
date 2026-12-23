/*
 * Renderers - A collection of useful renderers that are used to owner draw a cell in an ObjectListView
 *
 * Author: Phillip Piper
 * Date: 27/09/2008 9:15 AM
 *
 * Change log: 
 * v2.9
 * 2015-08-22   JPP  - Allow selected row back/fore colours to be specified for each row
 * 2015-06-23   JPP  - Added ColumnButtonRenderer plus general support for Buttons
 * 2015-06-22   JPP  - Added BaseRenderer.ConfigureItem() and ConfigureSubItem() to easily allow
 *                     other renderers to be chained for use within a primary renderer.
 *                   - Lots of tightening of hit tests and edit rectangles
 * 2015-05-15   JPP  - Handle renderering an Image when that Image is returned as an aspect.
 * v2.8
 * 2014-09-26   JPP  - Dispose of animation timer in a more robust fashion.
 * 2014-05-20   JPP  - Handle rendering disabled rows
 * v2.7
 * 2013-04-29   JPP  - Fixed bug where Images were not vertically aligned
 * v2.6
 * 2012-10-26   JPP  - Hit detection will no longer report check box hits on columns without checkboxes.
 * 2012-07-13   JPP  - [Breaking change] Added preferedSize parameter to IRenderer.GetEditRectangle().
 * v2.5.1
 * 2012-07-14   JPP  - Added CellPadding to various places. Replaced DescribedTaskRenderer.CellPadding.
 * 2012-07-11   JPP  - Added CellVerticalAlignment to various places allow cell contents to be vertically
 *                     aligned (rather than always being centered).
 * v2.5
 * 2010-08-24   JPP  - CheckBoxRenderer handles hot boxes and correctly vertically centers the box.
 * 2010-06-23   JPP  - Major rework of HighlightTextRenderer. Now uses TextMatchFilter directly.
 *                     Draw highlighting underneath text to improve legibility. Works with new
 *                     TextMatchFilter capabilities.
 * v2.4
 * 2009-10-30   JPP  - Plugged possible resource leak by using using() with CreateGraphics()
 * v2.3
 * 2009-09-28   JPP  - Added DescribedTaskRenderer
 * 2009-09-01   JPP  - Correctly handle an ImageRenderer's handling of an aspect that holds
 *                     the image to be displayed at Byte[].
 * 2009-08-29   JPP  - Fixed bug where some of a cell's background was not erased. 
 * 2009-08-15   JPP  - Correctly MeasureText() using the appropriate graphic context
 *                   - Handle translucent selection setting
 * v2.2.1
 * 2009-07-24   JPP  - Try to honour CanWrap setting when GDI rendering text.
 * 2009-07-11   JPP  - Correctly calculate edit rectangle for subitems of a tree view
 *                     (previously subitems were indented in the same way as the primary column)
 * v2.2
 * 2009-06-06   JPP  - Tweaked text rendering so that column 0 isn't ellipsed unnecessarily.
 * 2009-05-05   JPP  - Added Unfocused foreground and background colors 
 *                     (thanks to Christophe Hosten)
 * 2009-04-21   JPP  - Fixed off-by-1 error when calculating text widths. This caused
 *                     middle and right aligned columns to always wrap one character
 *                     when printed using ListViewPrinter (SF#2776634).
 * 2009-04-11   JPP  - Correctly renderer checkboxes when RowHeight is non-standard
 * 2009-04-06   JPP  - Allow for item indent when calculating edit rectangle
 * v2.1
 * 2009-02-24   JPP  - Work properly with ListViewPrinter again
 * 2009-01-26   JPP  - AUSTRALIA DAY (why aren't I on holidays!)
 *                   - Major overhaul of renderers. Now uses IRenderer interface.
 *                   - ImagesRenderer and FlagsRenderer<T> are now defunct.
 *                     The names are retained for backward compatibility.
 * 2009-01-23   JPP  - Align bitmap AND text according to column alignment (previously
 *                     only text was aligned and bitmap was always to the left).
 * 2009-01-21   JPP  - Changed to use TextRenderer rather than native GDI routines.
 * 2009-01-20   JPP  - Draw images directly from image list if possible. 30% faster!
 *                   - Tweaked some spacings to look more like native ListView
 *                   - Text highlight for non FullRowSelect is now the right color
 *                     when the control doesn't have focus.
 *                   - Commented out experimental animations. Still needs work.
 * 2009-01-19   JPP  - Changed to draw text using GDI routines. Looks more like
 *                     native control this way. Set UseGdiTextRendering to false to 
 *                     revert to previous behavior.
 * 2009-01-15   JPP  - Draw background correctly when control is disabled
 *                   - Render checkboxes using CheckBoxRenderer
 * v2.0.1
 * 2008-12-29   JPP  - Render text correctly when HideSelection is true.
 * 2008-12-26   JPP  - BaseRenderer now works correctly in all Views
 * 2008-12-23   JPP  - Fixed two small bugs in BarRenderer
 * v2.0
 * 2008-10-26   JPP  - Don't owner draw when in Design mode
 * 2008-09-27   JPP  - Separated from ObjectListView.cs
 * 
 * Copyright (C) 2006-2014 Phillip Piper
 * 
 * TO DO:
 * - Hit detection on renderers doesn't change the controls standard selection behavior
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
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using System.Windows.Forms.VisualStyles;
using Timer = System.Threading.Timer;

namespace BrightIdeasSoftware {




    public interface IRenderer {








        bool RenderItem(DrawListViewItemEventArgs e, Graphics g, Rectangle itemBounds, Object rowObject);









        bool RenderSubItem(DrawListViewSubItemEventArgs e, Graphics g, Rectangle cellBounds, Object rowObject);








        void HitTest(OlvListViewHitTestInfo hti, int x, int y);










        Rectangle GetEditRectangle(Graphics g, Rectangle cellBounds, OLVListItem item, int subItemIndex, Size preferredSize);
    }





    public interface IFilterAwareRenderer
    {
        IModelFilter Filter { get; set; }
    }




    [Browsable(true),
     ToolboxItem(false)]
    public class AbstractRenderer : Component, IRenderer {
        #region IRenderer Members









        public virtual bool RenderItem(DrawListViewItemEventArgs e, Graphics g, Rectangle itemBounds, object rowObject) {
            return true;
        }









        public virtual bool RenderSubItem(DrawListViewSubItemEventArgs e, Graphics g, Rectangle cellBounds, object rowObject) {
            return false;
        }








        public virtual void HitTest(OlvListViewHitTestInfo hti, int x, int y) {}










        public virtual Rectangle GetEditRectangle(Graphics g, Rectangle cellBounds, OLVListItem item, int subItemIndex, Size preferredSize) {
            return cellBounds;
        }

        #endregion
    }




    [ToolboxItem(false)]
    internal class Version1Renderer : AbstractRenderer {
        public Version1Renderer(RenderDelegate renderDelegate) {
            RenderDelegate = renderDelegate;
        }




        public RenderDelegate RenderDelegate;

        #region IRenderer Members

        public override bool RenderSubItem(DrawListViewSubItemEventArgs e, Graphics g, Rectangle cellBounds, object rowObject) {
            if (RenderDelegate == null)
                return base.RenderSubItem(e, g, cellBounds, rowObject);
            else
                return RenderDelegate(e, g, cellBounds, rowObject);
        }

        #endregion
    }








    [Browsable(true),
     ToolboxItem(true)]
    public class BaseRenderer : AbstractRenderer {
        internal const TextFormatFlags NormalTextFormatFlags = TextFormatFlags.NoPrefix |
                                                               TextFormatFlags.EndEllipsis |
                                                               TextFormatFlags.PreserveGraphicsTranslateTransform;

        #region Configuration Properties





        [Category("Appearance"),
         Description("Can the renderer wrap text that does not fit completely within the cell"),
         DefaultValue(false)]
        public bool CanWrap {
            get { return canWrap; }
            set {
                canWrap = value;
                if (canWrap)
                    UseGdiTextRendering = false;
            }
        }
        private bool canWrap;










        [Category("ObjectListView"),
         Description("The number of pixels that renderer will leave empty around the edge of the cell"),
         DefaultValue(null)]
        public Rectangle? CellPadding {
            get { return cellPadding; }
            set { cellPadding = value; }
        }
        private Rectangle? cellPadding;




        [Browsable(false)]
        public HorizontalAlignment CellHorizontalAlignment
        {
            get { return Column == null ? HorizontalAlignment.Left : Column.TextAlign; }
        }









        [Category("ObjectListView"),
         Description("How will cell values be vertically aligned?"),
         DefaultValue(null)]
        public virtual StringAlignment? CellVerticalAlignment {
            get { return cellVerticalAlignment; }
            set { cellVerticalAlignment = value; }
        }
        private StringAlignment? cellVerticalAlignment;





        [Browsable(false)]
        protected virtual Rectangle? EffectiveCellPadding {
            get {
                if (cellPadding.HasValue)
                    return cellPadding.Value;

                if (OLVSubItem != null && OLVSubItem.CellPadding.HasValue)
                    return OLVSubItem.CellPadding.Value;

                if (ListItem != null && ListItem.CellPadding.HasValue)
                    return ListItem.CellPadding.Value;

                if (Column != null && Column.CellPadding.HasValue)
                    return Column.CellPadding.Value;

                if (ListView != null && ListView.CellPadding.HasValue)
                    return ListView.CellPadding.Value;

                return null;
            }
        }





        [Browsable(false)]
        protected virtual StringAlignment EffectiveCellVerticalAlignment {
            get {
                if (cellVerticalAlignment.HasValue)
                    return cellVerticalAlignment.Value;

                if (OLVSubItem != null && OLVSubItem.CellVerticalAlignment.HasValue)
                    return OLVSubItem.CellVerticalAlignment.Value;

                if (ListItem != null && ListItem.CellVerticalAlignment.HasValue)
                    return ListItem.CellVerticalAlignment.Value;

                if (Column != null && Column.CellVerticalAlignment.HasValue)
                    return Column.CellVerticalAlignment.Value;

                if (ListView != null)
                    return ListView.CellVerticalAlignment;

                return StringAlignment.Center;
            }
        }




        [Category("Appearance"),
         Description("The image list from which keyed images will be fetched for drawing. If this is not given, the small ImageList from the ObjectListView will be used"),
         DefaultValue(null)]
        public ImageList ImageList {
            get { return imageList; }
            set { imageList = value; }
        }

        private ImageList imageList;




        [Category("Appearance"),
         Description("When rendering multiple images, how many pixels should be between each image?"),
         DefaultValue(1)]
        public int Spacing {
            get { return spacing; }
            set { spacing = value; }
        }

        private int spacing = 1;





        [Category("Appearance"),
         Description("Should text be rendered using GDI routines?"),
         DefaultValue(true)]
        public virtual bool UseGdiTextRendering {
            get {

                return !IsPrinting && useGdiTextRendering;
            }
            set { useGdiTextRendering = value; }
        }
        private bool useGdiTextRendering = true;

        #endregion

        #region State Properties




        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Object Aspect {
            get {
                if (aspect == null)
                    aspect = column.GetValue(rowObject);
                return aspect;
            }
            set { aspect = value; }
        }

        private Object aspect;




        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Rectangle Bounds {
            get { return bounds; }
            set { bounds = value; }
        }

        private Rectangle bounds;




        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public OLVColumn Column {
            get { return column; }
            set { column = value; }
        }

        private OLVColumn column;




        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public DrawListViewItemEventArgs DrawItemEvent {
            get { return drawItemEventArgs; }
            set { drawItemEventArgs = value; }
        }

        private DrawListViewItemEventArgs drawItemEventArgs;




        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public DrawListViewSubItemEventArgs Event {
            get { return eventArgs; }
            set { eventArgs = value; }
        }

        private DrawListViewSubItemEventArgs eventArgs;




        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Font Font {
            get {
                if (font != null || ListItem == null)
                    return font;

                if (SubItem == null || ListItem.UseItemStyleForSubItems)
                    return ListItem.Font;

                return SubItem.Font;
            }
            set { font = value; }
        }

        private Font font;




        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public ImageList ImageListOrDefault {
            get { return ImageList ?? ListView.SmallImageList; }
        }




        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool IsDrawBackground {
            get { return !IsPrinting; }
        }




        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool IsItemSelected {
            get { return isItemSelected; }
            set { isItemSelected = value; }
        }

        private bool isItemSelected;




        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool IsPrinting {
            get { return isPrinting; }
            set { isPrinting = value; }
        }

        private bool isPrinting;




        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public OLVListItem ListItem {
            get { return listItem; }
            set { listItem = value; }
        }

        private OLVListItem listItem;




        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public ObjectListView ListView {
            get { return objectListView; }
            set { objectListView = value; }
        }

        private ObjectListView objectListView;





        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public OLVListSubItem OLVSubItem {
            get { return listSubItem; }
        }




        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Object RowObject {
            get { return rowObject; }
            set { rowObject = value; }
        }

        private Object rowObject;




        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public OLVListSubItem SubItem {
            get { return listSubItem; }
            set { listSubItem = value; }
        }

        private OLVListSubItem listSubItem;




        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Brush TextBrush {
            get {
                if (textBrush == null)
                    return new SolidBrush(GetForegroundColor());
                else
                    return textBrush;
            }
            set { textBrush = value; }
        }

        private Brush textBrush;













        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool UseCustomCheckboxImages {
            get { return useCustomCheckboxImages; }
            set { useCustomCheckboxImages = value; }
        }

        private bool useCustomCheckboxImages;

        private void ClearState() {
            Event = null;
            DrawItemEvent = null;
            Aspect = null;
            Font = null;
            TextBrush = null;
        }

        #endregion

        #region Utilities








        protected virtual Rectangle AlignRectangle(Rectangle outer, Rectangle inner) {
            Rectangle r = new Rectangle(outer.Location, inner.Size);


            if (inner.Width < outer.Width) {
                r.X = AlignHorizontally(outer, inner);
            }


            if (inner.Height < outer.Height) {
                r.Y = AlignVertically(outer, inner);
            }

            return r;
        }








        protected int AlignHorizontally(Rectangle outer, Rectangle inner) {
            HorizontalAlignment alignment = CellHorizontalAlignment;
            switch (alignment) {
                case HorizontalAlignment.Left:
                    return outer.Left + 1;
                case HorizontalAlignment.Center:
                    return outer.Left + ((outer.Width - inner.Width) / 2);
                case HorizontalAlignment.Right:
                    return outer.Right - inner.Width - 1;
                default:
                    throw new ArgumentOutOfRangeException();
            }
        }









        protected int AlignVertically(Rectangle outer, Rectangle inner) {
            return AlignVertically(outer, inner.Height);
        }








        protected int AlignVertically(Rectangle outer, int innerHeight) {
            switch (EffectiveCellVerticalAlignment) {
                case StringAlignment.Near:
                    return outer.Top + 1;
                case StringAlignment.Center:
                    return outer.Top + ((outer.Height - innerHeight) / 2);
                case StringAlignment.Far:
                    return outer.Bottom - innerHeight - 1;
                default:
                    throw new ArgumentOutOfRangeException();
            }
        }








        protected virtual Rectangle CalculateAlignedRectangle(Graphics g, Rectangle r) {
            if (Column == null)
                return r;

            Rectangle contentRectangle = new Rectangle(Point.Empty, CalculateContentSize(g, r));
            return AlignRectangle(r, contentRectangle);
        }







        protected virtual Size CalculateContentSize(Graphics g, Rectangle r)
        {
            Size checkBoxSize = CalculatePrimaryCheckBoxSize(g);
            Size imageSize = CalculateImageSize(g, GetImageSelector());
            Size textSize = CalculateTextSize(g, GetText(), r.Width - (checkBoxSize.Width + imageSize.Width));



            int width = Math.Min(r.Width, checkBoxSize.Width + imageSize.Width + textSize.Width);
            int componentMaxHeight = Math.Max(checkBoxSize.Height, Math.Max(imageSize.Height, textSize.Height));
            int height = Math.Min(r.Height, componentMaxHeight);

            return new Size(width, height);
        }







        protected Rectangle CalculateCheckBoxBounds(Graphics g, Rectangle cellBounds) {
            Size checkBoxSize = CalculateCheckBoxSize(g);
            return AlignRectangle(cellBounds, new Rectangle(0, 0, checkBoxSize.Width, checkBoxSize.Height));
        }
        
        







        protected virtual Size CalculateCheckBoxSize(Graphics g)
        {
            if (UseCustomCheckboxImages && ListView.StateImageList != null)
                return ListView.StateImageList.ImageSize;

            return CheckBoxRenderer.GetGlyphSize(g, CheckBoxState.UncheckedNormal);
        }








        protected virtual Size CalculatePrimaryCheckBoxSize(Graphics g) {
            if (!ListView.CheckBoxes || !ColumnIsPrimary)
                return Size.Empty;
            
            Size size = CalculateCheckBoxSize(g);
            size.Width += 6;
            return size;
        }







        protected virtual int CalculateImageWidth(Graphics g, object imageSelector)
        {
            return CalculateImageSize(g, imageSelector).Width + 2;
        }







        protected virtual int CalculateImageHeight(Graphics g, object imageSelector)
        {
            return CalculateImageSize(g, imageSelector).Height;
        }







        protected virtual Size CalculateImageSize(Graphics g, object imageSelector)
        {
            if (imageSelector == null || imageSelector == DBNull.Value)
                return Size.Empty;


            ImageList il = ImageListOrDefault;
            if (il != null)
            {
                int selectorAsInt = -1;

                if (imageSelector is Int32)
                    selectorAsInt = (Int32)imageSelector;
                else
                {
                    if (imageSelector is string selectorAsString)
                        selectorAsInt = il.Images.IndexOfKey(selectorAsString);
                }
                if (selectorAsInt >= 0)
                    return il.ImageSize;
            }


            if (imageSelector is Image image)
                return image.Size;

            return Size.Empty;
        }








        protected virtual int CalculateTextWidth(Graphics g, string txt, int width)
        {
            if (String.IsNullOrEmpty(txt))
                return 0;

            return CalculateTextSize(g, txt, width).Width;
        }








        protected virtual Size CalculateTextSize(Graphics g, string txt, int width)
        {
            if (String.IsNullOrEmpty(txt))
                return Size.Empty;

            if (UseGdiTextRendering)
            {
                Size proposedSize = new Size(width, Int32.MaxValue);
                return TextRenderer.MeasureText(g, txt, Font, proposedSize, NormalTextFormatFlags);
            }
            

            using (StringFormat fmt = new StringFormat()) {
                fmt.Trimming = StringTrimming.EllipsisCharacter;
                SizeF sizeF = g.MeasureString(txt, Font, width, fmt);
                return new Size(1 + (int)sizeF.Width, 1 + (int)sizeF.Height);
            }
        }





        public virtual Color GetBackgroundColor() {
            if (!ListView.Enabled)
                return SystemColors.Control;

            if (IsItemSelected && !ListView.UseTranslucentSelection && ListView.FullRowSelect)
                return GetSelectedBackgroundColor();

            if (SubItem == null || ListItem.UseItemStyleForSubItems)
                return ListItem.BackColor;

            return SubItem.BackColor;
        }





        public virtual Color GetSelectedBackgroundColor() {
            if (ListView.Focused) 
                return ListItem.SelectedBackColor ?? ListView.SelectedBackColorOrDefault;

            if (!ListView.HideSelection)
                return ListView.UnfocusedSelectedBackColorOrDefault;

            return ListItem.BackColor;
        }





        public virtual Color GetForegroundColor() {
            if (IsItemSelected && 
                !ListView.UseTranslucentSelection &&
                (ColumnIsPrimary || ListView.FullRowSelect)) 
                return GetSelectedForegroundColor();

            return SubItem == null || ListItem.UseItemStyleForSubItems ? ListItem.ForeColor : SubItem.ForeColor;
        }





        public virtual Color GetSelectedForegroundColor()
        {
            if (ListView.Focused)
                return ListItem.SelectedForeColor ?? ListView.SelectedForeColorOrDefault;

            if (!ListView.HideSelection)
                return ListView.UnfocusedSelectedForeColorOrDefault;

            return SubItem == null || ListItem.UseItemStyleForSubItems ? ListItem.ForeColor : SubItem.ForeColor;
        }





        protected virtual Image GetImage() {
            return GetImage(GetImageSelector());
        }











        protected virtual Image GetImage(Object imageSelector) {
            if (imageSelector == null || imageSelector == DBNull.Value)
                return null;

            ImageList il = ImageListOrDefault;
            if (il != null) {
                if (imageSelector is Int32) {
                    Int32 index = (Int32) imageSelector;
                    if (index < 0 || index >= il.Images.Count)
                        return null;

                    return il.Images[index];
                }

                if (imageSelector is string str) {
                    if (il.Images.ContainsKey(str))
                        return il.Images[str];

                    return null;
                }
            }

            return imageSelector as Image;
        }



        protected virtual Object GetImageSelector() {
            return ColumnIsPrimary ? ListItem.ImageSelector : OLVSubItem.ImageSelector;
        }





        protected virtual string GetText() {
            return SubItem == null ? ListItem.Text : SubItem.Text;
        }





        [Obsolete("Use GetBackgroundColor() instead")]
        protected virtual Color GetTextBackgroundColor() {
            return Color.Red;
        }

        #endregion

        #region IRenderer members









        public override bool RenderItem(DrawListViewItemEventArgs e, Graphics g, Rectangle itemBounds, object model) {
            ConfigureItem(e, itemBounds, model);
            return OptionalRender(g, itemBounds);
        }








        public virtual void ConfigureItem(DrawListViewItemEventArgs e, Rectangle itemBounds, object model)
        {
            ClearState();

            DrawItemEvent = e;
            ListItem = (OLVListItem)e.Item;
            SubItem = null;
            ListView = (ObjectListView)ListItem.ListView;
            Column = ListView.GetColumn(0);
            RowObject = model;
            Bounds = itemBounds;
            IsItemSelected = ListItem.Selected && ListItem.Enabled;
        }









        public override bool RenderSubItem(DrawListViewSubItemEventArgs e, Graphics g, Rectangle cellBounds, object model) {
            ConfigureSubItem(e, cellBounds, model);
            return OptionalRender(g, cellBounds);
        }








        public virtual void ConfigureSubItem(DrawListViewSubItemEventArgs e, Rectangle cellBounds, object model) {
            ClearState();

            Event = e;
            ListItem = (OLVListItem)e.Item;
            SubItem = (OLVListSubItem)e.SubItem;
            ListView = (ObjectListView)ListItem.ListView;
            Column = (OLVColumn)e.Header;
            RowObject = model;
            Bounds = cellBounds;
            IsItemSelected = ListItem.Selected && ListItem.Enabled;
        }







        public override void HitTest(OlvListViewHitTestInfo hti, int x, int y) {
            ClearState();

            ListView = hti.ListView;
            ListItem = hti.Item;
            SubItem = hti.SubItem;
            Column = hti.Column;
            RowObject = hti.RowObject;
            IsItemSelected = ListItem.Selected && ListItem.Enabled;
            if (SubItem == null)
                Bounds = ListItem.Bounds;
            else
                Bounds = ListItem.GetSubItemBounds(Column.Index);

            using (Graphics g = ListView.CreateGraphics()) {
                HandleHitTest(g, hti, x, y);
            }
        }










        public override Rectangle GetEditRectangle(Graphics g, Rectangle cellBounds, OLVListItem item, int subItemIndex, Size preferredSize) {
            ClearState();

            ListView = (ObjectListView) item.ListView;
            ListItem = item;
            SubItem = item.GetSubItem(subItemIndex);
            Column = ListView.GetColumn(subItemIndex);
            RowObject = item.RowObject;
            IsItemSelected = ListItem.Selected && ListItem.Enabled;
            Bounds = cellBounds;

            return HandleGetEditRectangle(g, cellBounds, item, subItemIndex, preferredSize);
        }

        #endregion

        #region IRenderer implementation














        public virtual bool OptionalRender(Graphics g, Rectangle r) {
            if (ListView.View != View.Details)
                return false;

            Render(g, r);
            return true;
        }









        public virtual void Render(Graphics g, Rectangle r) {
            StandardRender(g, r);
        }








        protected virtual void HandleHitTest(Graphics g, OlvListViewHitTestInfo hti, int x, int y) {
            Rectangle r = CalculateAlignedRectangle(g, ApplyCellPadding(Bounds));
            StandardHitTest(g, hti, r, x, y);
        }










        protected virtual Rectangle HandleGetEditRectangle(Graphics g, Rectangle cellBounds, OLVListItem item, int subItemIndex, Size preferredSize) {







            if (GetType() == typeof (BaseRenderer))
                return StandardGetEditRectangle(g, cellBounds, preferredSize);


            if (cellBounds.Height != preferredSize.Height)
                cellBounds.Y += (cellBounds.Height - preferredSize.Height) / 2;

            return cellBounds;
        }

        #endregion

        #region Standard IRenderer implementations






        protected void StandardRender(Graphics g, Rectangle r) {
            DrawBackground(g, r);


            if (ColumnIsPrimary && CellHorizontalAlignment == HorizontalAlignment.Left ) {
                r.X += 3;
                r.Width -= 1;
            }
            r = ApplyCellPadding(r);
            DrawAlignedImageAndText(g, r);


            if (ObjectListView.ShowCellPaddingBounds)
                g.DrawRectangle(Pens.Purple, r);
        }






        public virtual Rectangle ApplyCellPadding(Rectangle r) {
            Rectangle? padding = EffectiveCellPadding;
            if (!padding.HasValue)
                return r;

            Rectangle paddingRectangle = padding.Value;
            r.Width -= paddingRectangle.Right;
            r.Height -= paddingRectangle.Bottom;
            r.Offset(paddingRectangle.Location);
            return r;
        }









        protected virtual void StandardHitTest(Graphics g, OlvListViewHitTestInfo hti, Rectangle alignedContentRectangle, int x, int y) {
            Rectangle r = alignedContentRectangle;


            if (ColumnIsPrimary && CellHorizontalAlignment == HorizontalAlignment.Left && !(this is TreeListView.TreeRenderer)) {
                r.X += 3;
                r.Width -= 1;
            }
            int width = 0;


            if (ColumnIsPrimary && ListView.CheckBoxes) {
                Size checkBoxSize = CalculateCheckBoxSize(g);
                int checkBoxTop = AlignVertically(r, checkBoxSize.Height);
                Rectangle r3 = new Rectangle(r.X, checkBoxTop, checkBoxSize.Width, checkBoxSize.Height);
                width = r3.Width + 6;

                if (r3.Contains(x, y)) {
                    hti.HitTestLocation = HitTestLocation.CheckBox;
                    return;
                }
            }




            r.X += width;
            r.Width -= width;
            width = CalculateImageWidth(g, GetImageSelector());
            Rectangle rTwo = r;
            rTwo.Width = width;

            if (rTwo.Contains(x, y)) {
                if (Column != null && (Column.Index > 0 && Column.CheckBoxes))
                    hti.HitTestLocation = HitTestLocation.CheckBox;
                else
                    hti.HitTestLocation = HitTestLocation.Image;
                return;
            }


            r.X += width;
            r.Width -= width;
            width = CalculateTextWidth(g, GetText(), r.Width);
            rTwo = r;
            rTwo.Width = width;

            if (rTwo.Contains(x, y)) {
                hti.HitTestLocation = HitTestLocation.Text;
                return;
            }

            hti.HitTestLocation = HitTestLocation.InCell;
        }











        protected virtual Rectangle StandardGetEditRectangle(Graphics g, Rectangle cellBounds, Size preferredSize) {

            Size contentSize = CalculateContentSize(g, cellBounds);
            int contentWidth = Column.CellEditUseWholeCellEffective ? cellBounds.Width : contentSize.Width;
            Rectangle editControlBounds = CalculatePaddedAlignedBounds(g, cellBounds, new Size(contentWidth, preferredSize.Height));

            Size checkBoxSize = CalculatePrimaryCheckBoxSize(g);
            int imageWidth = CalculateImageWidth(g, GetImageSelector());

            int width = checkBoxSize.Width + imageWidth;


            if (ListItem.IndentCount > 0) {
                int indentWidth = ListView.SmallImageSize.Width * ListItem.IndentCount;
                width += indentWidth;
            }

            editControlBounds.X += width;
            editControlBounds.Width -= width;

            if (editControlBounds.Width < 50)
                editControlBounds.Width = 50;
            if (editControlBounds.Right > cellBounds.Right)
                editControlBounds.Width = cellBounds.Right - editControlBounds.Left;

            return editControlBounds;
        }









        protected Rectangle CalculatePaddedAlignedBounds(Graphics g, Rectangle cellBounds, Size preferredSize) {
            Rectangle r = ApplyCellPadding(cellBounds);
            r = AlignRectangle(r, new Rectangle(Point.Empty, preferredSize));
            return r;
        }

        #endregion

        #region Drawing routines











        protected virtual void DrawAlignedImage(Graphics g, Rectangle r, Image image) {
            if (image == null)
                return;


            Rectangle imageBounds = new Rectangle(r.Location, image.Size);



            if (image.Height > r.Height) {
                float scaleRatio = (float) r.Height / (float) image.Height;
                imageBounds.Width = (int) ((float) image.Width * scaleRatio);
                imageBounds.Height = r.Height - 1;
            }


            Rectangle alignRectangle = AlignRectangle(r, imageBounds);
            if (ListItem.Enabled)
                g.DrawImage(image, alignRectangle);
            else
                ControlPaint.DrawImageDisabled(g, image, alignRectangle.X, alignRectangle.Y, GetBackgroundColor());
        }






        protected virtual void DrawAlignedImageAndText(Graphics g, Rectangle r)
        {
            DrawImageAndText(g, r);
        }






        protected virtual void DrawBackground(Graphics g, Rectangle r) {
            if (!IsDrawBackground)
                return;

            Color backgroundColor = GetBackgroundColor();

            using (Brush brush = new SolidBrush(backgroundColor)) {
                g.FillRectangle(brush, r.X - 1, r.Y - 1, r.Width + 2, r.Height + 2);
            }
        }






        protected virtual int DrawCheckBox(Graphics g, Rectangle r) {




            Size checkBoxSize = CalculateCheckBoxSize(g);
            Point checkBoxLocation = new Point(r.X, AlignVertically(r, checkBoxSize.Height));

            if (IsPrinting || UseCustomCheckboxImages) {
                int imageIndex = ListItem.StateImageIndex;
                if (ListView.StateImageList == null || imageIndex < 0 || imageIndex >= ListView.StateImageList.Images.Count)
                    return 0;

                return DrawImage(g, new Rectangle(checkBoxLocation, checkBoxSize), ListView.StateImageList.Images[imageIndex]) + 4;
            }

            CheckBoxState boxState = GetCheckBoxState(ListItem.CheckState);
            CheckBoxRenderer.DrawCheckBox(g, checkBoxLocation, boxState);
            return checkBoxSize.Width;
        }






        protected virtual CheckBoxState GetCheckBoxState(CheckState checkState) {


            if (IsCheckBoxDisabled) {
                switch (checkState) {
                    case CheckState.Checked:
                        return CheckBoxState.CheckedDisabled;
                    case CheckState.Unchecked:
                        return CheckBoxState.UncheckedDisabled;
                    default:
                        return CheckBoxState.MixedDisabled;
                }
            }


            if (IsCheckboxHot) {
                switch (checkState) {
                    case CheckState.Checked:
                        return CheckBoxState.CheckedHot;
                    case CheckState.Unchecked:
                        return CheckBoxState.UncheckedHot;
                    default:
                        return CheckBoxState.MixedHot;
                }
            }


            switch (checkState) {
                case CheckState.Checked:
                    return CheckBoxState.CheckedNormal;
                case CheckState.Unchecked:
                    return CheckBoxState.UncheckedNormal;
                default:
                    return CheckBoxState.MixedNormal;
            }

        }




        protected virtual bool IsCheckBoxDisabled {
            get {
                if (ListItem != null && !ListItem.Enabled)
                    return true;

                if (!ListView.RenderNonEditableCheckboxesAsDisabled)
                    return false;

                return (ListView.CellEditActivation == ObjectListView.CellEditActivateMode.None ||
                        (Column != null && !Column.IsEditable));
            }
        }




        protected bool IsCellHot {
            get {
                return ListView != null &&
                       ListView.HotRowIndex == ListItem.Index &&
                       ListView.HotColumnIndex == (Column == null ? 0 : Column.Index);
            }
        }




        protected bool IsCheckboxHot {
            get {
                return IsCellHot && ListView.HotCellHitLocation == HitTestLocation.CheckBox;
            }
        }







        protected virtual int DrawImage(Graphics g, Rectangle r, Object imageSelector) {
            if (imageSelector == null || imageSelector == DBNull.Value)
                return 0;


            ImageList il = ImageListOrDefault;
            if (il != null) {


                int selectorAsInt = -1;
                if (imageSelector is Int32) {
                    selectorAsInt = (Int32) imageSelector;
                    if (selectorAsInt >= il.Images.Count)
                        selectorAsInt = -1;
                } else {
                    if (imageSelector is string selectorAsString)
                        selectorAsInt = il.Images.IndexOfKey(selectorAsString);
                }




                if (selectorAsInt >= 0) {
                    if (!IsPrinting) {
                        if (il.ImageSize.Height < r.Height)
                            r.Y = AlignVertically(r, new Rectangle(Point.Empty, il.ImageSize));






                        Rectangle r2 = new Rectangle(r.X - Bounds.X, r.Y - Bounds.Y, r.Width, r.Height);
                        NativeMethods.DrawImageList(g, il, selectorAsInt, r2.X, r2.Y, IsItemSelected, !ListItem.Enabled);
                        return il.ImageSize.Width;
                    }



                    imageSelector = il.Images[selectorAsInt];
                }
            }


            if (imageSelector is not Image image)
                return 0;

            if (image.Size.Height < r.Height)
                r.Y = AlignVertically(r, new Rectangle(Point.Empty, image.Size));

            if (ListItem.Enabled)
                g.DrawImageUnscaled(image, r.X, r.Y);
            else
                ControlPaint.DrawImageDisabled(g, image, r.X, r.Y, GetBackgroundColor());

            return image.Width;
        }






        protected virtual void DrawImageAndText(Graphics g, Rectangle r) {
            int offset = 0;
            if (ListView.CheckBoxes && ColumnIsPrimary) {
                offset = DrawCheckBox(g, r) + 6;
                r.X += offset;
                r.Width -= offset;
            }

            offset = DrawImage(g, r, GetImageSelector());
            r.X += offset;
            r.Width -= offset;

            DrawText(g, r, GetText());
        }







        protected virtual int DrawImages(Graphics g, Rectangle r, ICollection imageSelectors) {

            List<Image> images = new List<Image>();
            foreach (Object selector in imageSelectors) {
                Image image = GetImage(selector);
                if (image != null)
                    images.Add(image);
            }


            int width = 0;
            int height = 0;
            foreach (Image image in images) {
                width += (image.Width + Spacing);
                height = Math.Max(height, image.Height);
            }


            Rectangle r2 = AlignRectangle(r, new Rectangle(0, 0, width, height));


            Color backgroundColor = GetBackgroundColor();
            Point pt = r2.Location;
            foreach (Image image in images) {
                if (ListItem.Enabled)
                    g.DrawImage(image, pt);
                else
                    ControlPaint.DrawImageDisabled(g, image, pt.X, pt.Y, backgroundColor);
                pt.X += (image.Width + Spacing);
            }


            return width;
        }







        public virtual void DrawText(Graphics g, Rectangle r, String txt) {
            if (String.IsNullOrEmpty(txt))
                return;

            if (UseGdiTextRendering)
                DrawTextGdi(g, r, txt);
            else
                DrawTextGdiPlus(g, r, txt);
        }













        protected virtual void DrawTextGdi(Graphics g, Rectangle r, String txt) {
            Color backColor = Color.Transparent;
            if (IsDrawBackground && IsItemSelected && ColumnIsPrimary && !ListView.FullRowSelect)
                backColor = GetSelectedBackgroundColor();

            TextFormatFlags flags = NormalTextFormatFlags | CellVerticalAlignmentAsTextFormatFlag;



            if (!CanWrap)
                flags |= TextFormatFlags.SingleLine;
            TextRenderer.DrawText(g, txt, Font, r, GetForegroundColor(), backColor, flags);
        }

        private bool ColumnIsPrimary {
            get { return Column != null && Column.Index == 0; }
        }





        protected TextFormatFlags CellVerticalAlignmentAsTextFormatFlag {
            get {
                switch (EffectiveCellVerticalAlignment) {
                    case StringAlignment.Near:
                        return TextFormatFlags.Top;
                    case StringAlignment.Center:
                        return TextFormatFlags.VerticalCenter;
                    case StringAlignment.Far:
                        return TextFormatFlags.Bottom;
                    default:
                        throw new ArgumentOutOfRangeException();
                }
            }
        }




        protected virtual StringFormat StringFormatForGdiPlus {
            get {
                StringFormat fmt = new StringFormat();
                fmt.LineAlignment = EffectiveCellVerticalAlignment;
                fmt.Trimming = StringTrimming.EllipsisCharacter;
                fmt.Alignment = Column == null ? StringAlignment.Near : Column.TextStringAlign;
                if (!CanWrap)
                    fmt.FormatFlags = StringFormatFlags.NoWrap;
                return fmt;
            }
        }





        protected virtual void DrawTextGdiPlus(Graphics g, Rectangle r, String txt) {
            using (StringFormat fmt = StringFormatForGdiPlus) {


                Font f = Font;
                if (IsDrawBackground && IsItemSelected && ColumnIsPrimary && !ListView.FullRowSelect) {
                    SizeF size = g.MeasureString(txt, f, r.Width, fmt);
                    Rectangle r2 = r;
                    r2.Width = (int) size.Width + 1;
                    using (Brush brush = new SolidBrush(GetSelectedBackgroundColor())) {
                        g.FillRectangle(brush, r2);
                    }
                }
                RectangleF rf = r;
                g.DrawString(txt, f, TextBrush, rf, fmt);
            }












        }

        #endregion
    }




    public class HighlightTextRenderer : BaseRenderer, IFilterAwareRenderer {
        #region Life and death




        public HighlightTextRenderer() {
            FramePen = Pens.DarkGreen;
            FillBrush = Brushes.Yellow;
        }





        public HighlightTextRenderer(TextMatchFilter filter)
            : this() {
            Filter = filter;
        }





        [Obsolete("Use HighlightTextRenderer(TextMatchFilter) instead", true)]
        public HighlightTextRenderer(string text) {}

        #endregion

        #region Configuration properties




        [Category("Appearance"),
         DefaultValue(3.0f),
         Description("How rounded will be the corners of the text match frame?")]
        public float CornerRoundness {
            get { return cornerRoundness; }
            set { cornerRoundness = value; }
        }

        private float cornerRoundness = 3.0f;





        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Brush FillBrush {
            get { return fillBrush; }
            set { fillBrush = value; }
        }

        private Brush fillBrush;





        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public TextMatchFilter Filter {
            get { return filter; }
            set { filter = value; }
        }

        private TextMatchFilter filter;




        IModelFilter IFilterAwareRenderer.Filter
        {
            get { return filter; }
            set { RegisterNewFilter(value); }
        }

        internal void RegisterNewFilter(IModelFilter newFilter) {
            if (newFilter is TextMatchFilter textFilter)
            {
                Filter = textFilter;
                return;
            }

            if (newFilter is CompositeFilter composite)
            {
                foreach (TextMatchFilter textSubFilter in composite.TextFilters)
                {
                    Filter = textSubFilter;
                    return;
                }
            }
            Filter = null; 
        } 





        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Pen FramePen {
            get { return framePen; }
            set { framePen = value; }
        }

        private Pen framePen;




        [Category("Appearance"),
         DefaultValue(true),
         Description("Will the frame around a text match will have rounded corners?")]
        public bool UseRoundedRectangle {
            get { return useRoundedRectangle; }
            set { useRoundedRectangle = value; }
        }

        private bool useRoundedRectangle = true;

        #endregion

        #region Compatibility properties




        [Obsolete("Set the Filter directly rather than just the text", true)]
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string TextToHighlight {
            get { return String.Empty; }
            set { }
        }






        [Obsolete("Set the Filter directly rather than just this setting", true)]
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public StringComparison StringComparison {
            get { return StringComparison.CurrentCultureIgnoreCase; }
            set { }
        }

        #endregion

        #region IRenderer interface overrides










        protected override Rectangle HandleGetEditRectangle(Graphics g, Rectangle cellBounds, OLVListItem item, int subItemIndex, Size preferredSize) {
            return StandardGetEditRectangle(g, cellBounds, preferredSize);
        }

        #endregion

        #region Rendering











        protected override void DrawTextGdi(Graphics g, Rectangle r, string txt) {
            if (ShouldDrawHighlighting)
                DrawGdiTextHighlighting(g, r, txt);

            base.DrawTextGdi(g, r, txt);
        }







        protected virtual void DrawGdiTextHighlighting(Graphics g, Rectangle r, string txt) {



            const int paddingAdjustment = 6;


            Font f = Font;

            foreach (CharacterRange range in Filter.FindAllMatchedRanges(txt)) {

                Size precedingTextSize = Size.Empty;
                if (range.First > 0) {
                    string precedingText = txt.Substring(0, range.First);
                    precedingTextSize = TextRenderer.MeasureText(g, precedingText, f, r.Size, NormalTextFormatFlags);
                    precedingTextSize.Width -= paddingAdjustment;
                }


                string highlightText = txt.Substring(range.First, range.Length);
                Size textToHighlightSize = TextRenderer.MeasureText(g, highlightText, f, r.Size, NormalTextFormatFlags);
                textToHighlightSize.Width -= paddingAdjustment;

                float textToHighlightLeft = r.X + precedingTextSize.Width + 1;
                float textToHighlightTop = AlignVertically(r, textToHighlightSize.Height);


                DrawSubstringFrame(g, textToHighlightLeft, textToHighlightTop, textToHighlightSize.Width, textToHighlightSize.Height);
            }
        }









        protected virtual void DrawSubstringFrame(Graphics g, float x, float y, float width, float height) {
            if (UseRoundedRectangle) {
                using (GraphicsPath path = GetRoundedRect(x, y, width, height, 3.0f)) {
                    if (FillBrush != null)
                        g.FillPath(FillBrush, path);
                    if (FramePen != null)
                        g.DrawPath(FramePen, path);
                }
            } else {
                if (FillBrush != null)
                    g.FillRectangle(FillBrush, x, y, width, height);
                if (FramePen != null)
                    g.DrawRectangle(FramePen, x, y, width, height);
            }
        }







        protected override void DrawTextGdiPlus(Graphics g, Rectangle r, string txt) {
            if (ShouldDrawHighlighting)
                DrawGdiPlusTextHighlighting(g, r, txt);

            base.DrawTextGdiPlus(g, r, txt);
        }







        protected virtual void DrawGdiPlusTextHighlighting(Graphics g, Rectangle r, string txt) {

            List<CharacterRange> ranges = new List<CharacterRange>(Filter.FindAllMatchedRanges(txt));

            if (ranges.Count == 0)
                return;

            using (StringFormat fmt = StringFormatForGdiPlus) {
                RectangleF rf = r;
                fmt.SetMeasurableCharacterRanges(ranges.ToArray());
                Region[] stringRegions = g.MeasureCharacterRanges(txt, Font, rf, fmt);

                foreach (Region region in stringRegions) {
                    RectangleF bounds = region.GetBounds(g);
                    DrawSubstringFrame(g, bounds.X - 1, bounds.Y - 1, bounds.Width + 2, bounds.Height);
                }
            }
        }

        #endregion

        #region Utilities




        protected bool ShouldDrawHighlighting {
            get { return Column == null || (Column.Searchable && Filter != null && Filter.HasComponents); }
        }












        protected GraphicsPath GetRoundedRect(float x, float y, float width, float height, float diameter) {
            return GetRoundedRect(new RectangleF(x, y, width, height), diameter);
        }









        protected GraphicsPath GetRoundedRect(RectangleF rect, float diameter) {
            GraphicsPath path = new GraphicsPath();

            if (diameter > 0) {
                RectangleF arc = new RectangleF(rect.X, rect.Y, diameter, diameter);
                path.AddArc(arc, 180, 90);
                arc.X = rect.Right - diameter;
                path.AddArc(arc, 270, 90);
                arc.Y = rect.Bottom - diameter;
                path.AddArc(arc, 0, 90);
                arc.X = rect.Left;
                path.AddArc(arc, 90, 90);
                path.CloseFigure();
            } else {
                path.AddRectangle(rect);
            }

            return path;
        }

        #endregion
    }





    public class MappedImageRenderer : BaseRenderer {






        public static MappedImageRenderer Boolean(Object trueImage, Object falseImage) {
            return new MappedImageRenderer(true, trueImage, false, falseImage);
        }








        public static MappedImageRenderer TriState(Object trueImage, Object falseImage, Object nullImage) {
            return new MappedImageRenderer(new Object[] {true, trueImage, false, falseImage, null, nullImage});
        }




        public MappedImageRenderer() {
            map = new Hashtable();
        }






        public MappedImageRenderer(Object key, Object image)
            : this() {
            Add(key, image);
        }








        public MappedImageRenderer(Object key1, Object image1, Object key2, Object image2)
            : this() {
            Add(key1, image1);
            Add(key2, image2);
        }





        public MappedImageRenderer(Object[] keysAndImages)
            : this() {
            if ((keysAndImages.GetLength(0) % 2) != 0)
                throw new ArgumentException("Array must have key/image pairs");

            for (int i = 0; i < keysAndImages.GetLength(0); i += 2)
                Add(keysAndImages[i], keysAndImages[i + 1]);
        }






        public void Add(Object value, Object image) {
            if (value == null)
                nullImage = image;
            else
                map[value] = image;
        }






        public override void Render(Graphics g, Rectangle r) {
            DrawBackground(g, r);
            r = ApplyCellPadding(r);

            if (Aspect is not ICollection aspectAsCollection)
                RenderOne(g, r, Aspect);
            else
                RenderCollection(g, r, aspectAsCollection);
        }







        protected void RenderCollection(Graphics g, Rectangle r, ICollection imageSelectors) {
            ArrayList images = new ArrayList();
            Image image = null;
            foreach (Object selector in imageSelectors) {
                if (selector == null)
                    image = GetImage(nullImage);
                else if (map.ContainsKey(selector))
                    image = GetImage(map[selector]);
                else
                    image = null;

                if (image != null)
                    images.Add(image);
            }

            DrawImages(g, r, images);
        }







        protected void RenderOne(Graphics g, Rectangle r, Object selector) {
            Image image = null;
            if (selector == null)
                image = GetImage(nullImage);
            else if (map.ContainsKey(selector))
                image = GetImage(map[selector]);

            if (image != null)
                DrawAlignedImage(g, r, image);
        }

        #region Private variables

        private Hashtable map;
        private Object nullImage;

        #endregion
    }




    public class CheckStateRenderer : BaseRenderer {





        public override void Render(Graphics g, Rectangle r) {
            DrawBackground(g, r);
            if (Column == null)
                return;
            r = ApplyCellPadding(r);
            CheckState state = Column.GetCheckState(RowObject);
            if (IsPrinting) {

                string key = ObjectListView.CHECKED_KEY;
                if (state == CheckState.Unchecked)
                    key = ObjectListView.UNCHECKED_KEY;
                if (state == CheckState.Indeterminate)
                    key = ObjectListView.INDETERMINATE_KEY;
                DrawAlignedImage(g, r, ImageListOrDefault.Images[key]);
            } else {
                r = CalculateCheckBoxBounds(g, r);
                CheckBoxRenderer.DrawCheckBox(g, r.Location, GetCheckBoxState(state));
            }
        }











        protected override Rectangle HandleGetEditRectangle(Graphics g, Rectangle cellBounds, OLVListItem item, int subItemIndex, Size preferredSize) {
            return CalculatePaddedAlignedBounds(g, cellBounds, preferredSize);
        }








        protected override void HandleHitTest(Graphics g, OlvListViewHitTestInfo hti, int x, int y) {
            Rectangle r = CalculateCheckBoxBounds(g, Bounds);
            if (r.Contains(x, y))
                hti.HitTestLocation = HitTestLocation.CheckBox;
        }
    }




















    public class ImageRenderer : BaseRenderer {



        public ImageRenderer() {
            stopwatch = new Stopwatch();
        }




        public ImageRenderer(bool startAnimations)
            : this() {
            Paused = !startAnimations;
        }




        protected override void Dispose(bool disposing) {
            Paused = true;
            base.Dispose(disposing);
        }

        #region Properties




        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool Paused {
            get { return isPaused; }
            set {
                if (isPaused == value)
                    return;

                isPaused = value;
                if (isPaused) {
                    StopTickler();
                    stopwatch.Stop();
                } else {
                    Tickler.Change(1, Timeout.Infinite);
                    stopwatch.Start();
                }
            }
        }

        private bool isPaused = true;

        private void StopTickler() {
            if (tickler == null)
                return;

            tickler.Dispose();
            tickler = null;
        }




        protected Timer Tickler {
            get {
                if (tickler == null)
                    tickler = new Timer(new TimerCallback(OnTimer), null, Timeout.Infinite, Timeout.Infinite);
                return tickler;
            }
        }

        #endregion

        #region Commands




        public void Pause() {
            Paused = true;
        }




        public void Unpause() {
            Paused = false;
        }

        #endregion

        #region Drawing






        public override void Render(Graphics g, Rectangle r) {
            DrawBackground(g, r);

            if (Aspect == null || Aspect == DBNull.Value)
                return;
            r = ApplyCellPadding(r);

            if (Aspect is Byte[]) {
                DrawAlignedImage(g, r, GetImageFromAspect());
            } else {
                if (Aspect is not ICollection imageSelectors)
                    DrawAlignedImage(g, r, GetImageFromAspect());
                else
                    DrawImages(g, r, imageSelectors);
            }
        }











        protected Image GetImageFromAspect() {

            if (OLVSubItem != null && OLVSubItem.ImageSelector is Image) {
                if (OLVSubItem.AnimationState == null)
                    return (Image) OLVSubItem.ImageSelector;
                else
                    return OLVSubItem.AnimationState.image;
            }






            Image image = Aspect as Image;
            if (image != null) {

            } else if (Aspect is Byte[]) {
                using (MemoryStream stream = new MemoryStream((Byte[]) Aspect)) {
                    try {
                        image = Image.FromStream(stream);
                    }
                    catch (ArgumentException) {

                    }
                }
            } else if (Aspect is Int32) {
                image = GetImage(Aspect);
            } else {
                String str = Aspect as String;
                if (!String.IsNullOrEmpty(str)) {
                    try {
                        image = Image.FromFile(str);
                    }
                    catch (FileNotFoundException) {
                        image = GetImage(Aspect);
                    }
                    catch (OutOfMemoryException) {
                        image = GetImage(Aspect);
                    }
                }
            }


            if (OLVSubItem != null && AnimationState.IsAnimation(image)) {
                OLVSubItem.AnimationState = new AnimationState(image);
            }


            if (OLVSubItem != null)
                OLVSubItem.ImageSelector = image;

            return image;
        }

        #endregion

        #region Events





        public void OnTimer(Object state) {

            if (IsListViewDead)
                return;

            if (Paused)
                return;

            if (ListView.InvokeRequired)
                ListView.Invoke((MethodInvoker) delegate { OnTimer(state); });
            else
                OnTimerInThread();
        }

        private bool IsListViewDead {
            get {

                return ListView == null ||
                       ListView.Disposing ||
                       ListView.IsDisposed ||
                       !ListView.IsHandleCreated;
            }
        }





        protected void OnTimerInThread() {





            if (IsListViewDead)
                return;

            if (Paused)
                return;



            if (ListView.View != View.Details || Column == null || Column.Index < 0) {
                Tickler.Change(1000, Timeout.Infinite);
                return;
            }

            long elapsedMilliseconds = stopwatch.ElapsedMilliseconds;
            int subItemIndex = Column.Index;
            long nextCheckAt = elapsedMilliseconds + 1000;
            Rectangle updateRect = new Rectangle();




            for (int i = 0; i < ListView.GetItemCount(); i++) {
                OLVListItem lvi = ListView.GetItem(i);


                OLVListSubItem lvsi = lvi.GetSubItem(subItemIndex);
                AnimationState state = lvsi.AnimationState;
                if (state == null || !state.IsValid)
                    continue;


                if (elapsedMilliseconds >= state.currentFrameExpiresAt) {
                    state.AdvanceFrame(elapsedMilliseconds);


                    if (updateRect.IsEmpty)
                        updateRect = lvsi.Bounds;
                    else
                        updateRect = Rectangle.Union(updateRect, lvsi.Bounds);
                }


                nextCheckAt = Math.Min(nextCheckAt, state.currentFrameExpiresAt);
            }


            if (!updateRect.IsEmpty)
                ListView.Invalidate(updateRect);


            Tickler.Change(nextCheckAt - elapsedMilliseconds, Timeout.Infinite);
        }

        #endregion




        internal class AnimationState {
            private const int PropertyTagTypeShort = 3;
            private const int PropertyTagTypeLong = 4;
            private const int PropertyTagFrameDelay = 0x5100;
            private const int PropertyTagLoopCount = 0x5101;






            public static bool IsAnimation(Image image) {
                if (image == null)
                    return false;
                else
                    return (new List<Guid>(image.FrameDimensionsList)).Contains(FrameDimension.Time.Guid);
            }




            public AnimationState() {
                imageDuration = new List<int>();
            }






            public AnimationState(Image image)
                : this() {
                if (!IsAnimation(image))
                    return;


                this.image = image;
                frameCount = this.image.GetFrameCount(FrameDimension.Time);




                foreach (PropertyItem pi in this.image.PropertyItems) {
                    if (pi.Id == PropertyTagFrameDelay) {
                        for (int i = 0; i < pi.Len; i += 4) {

                            int delay = (pi.Value[i + 3] << 24) + (pi.Value[i + 2] << 16) + (pi.Value[i + 1] << 8) + pi.Value[i];
                            imageDuration.Add(delay * 10);
                        }
                        break;
                    }
                }


                Debug.Assert(imageDuration.Count == frameCount, "There should be as many frame durations as there are frames.");
            }




            public bool IsValid {
                get { return (image != null && frameCount > 0); }
            }




            public void AdvanceFrame(long millisecondsNow) {
                currentFrame = (currentFrame + 1) % frameCount;
                currentFrameExpiresAt = millisecondsNow + imageDuration[currentFrame];
                image.SelectActiveFrame(FrameDimension.Time, currentFrame);
            }

            internal int currentFrame;
            internal long currentFrameExpiresAt;
            internal Image image;
            internal List<int> imageDuration;
            internal int frameCount;
        }

        #region Private variables

        private Timer tickler;
        private Stopwatch stopwatch;

        #endregion
    }




    public class BarRenderer : BaseRenderer {
        #region Constructors




        public BarRenderer()
            : base() {}




        public BarRenderer(int minimum, int maximum)
            : this() {
            MinimumValue = minimum;
            MaximumValue = maximum;
        }




        public BarRenderer(Pen pen, Brush brush)
            : this() {
            Pen = pen;
            Brush = brush;
            UseStandardBar = false;
        }




        public BarRenderer(int minimum, int maximum, Pen pen, Brush brush)
            : this(minimum, maximum) {
            Pen = pen;
            Brush = brush;
            UseStandardBar = false;
        }




        public BarRenderer(Pen pen, Color start, Color end)
            : this() {
            Pen = pen;
            SetGradient(start, end);
        }




        public BarRenderer(int minimum, int maximum, Pen pen, Color start, Color end)
            : this(minimum, maximum) {
            Pen = pen;
            SetGradient(start, end);
        }

        #endregion

        #region Configuration Properties




        [Category("ObjectListView"),
         Description("Should this bar be drawn in the system style?"),
         DefaultValue(true)]
        public bool UseStandardBar {
            get { return useStandardBar; }
            set { useStandardBar = value; }
        }

        private bool useStandardBar = true;




        [Category("ObjectListView"),
         Description("How many pixels in from our cell border will this bar be drawn"),
         DefaultValue(2)]
        public int Padding {
            get { return padding; }
            set { padding = value; }
        }

        private int padding = 2;





        [Category("ObjectListView"),
         Description("The color of the interior of the bar"),
         DefaultValue(typeof (Color), "AliceBlue")]
        public Color BackgroundColor {
            get { return backgroundColor; }
            set { backgroundColor = value; }
        }

        private Color backgroundColor = Color.AliceBlue;




        [Category("ObjectListView"),
         Description("What color should the frame of the progress bar be"),
         DefaultValue(typeof (Color), "Black")]
        public Color FrameColor {
            get { return frameColor; }
            set { frameColor = value; }
        }

        private Color frameColor = Color.Black;




        [Category("ObjectListView"),
         Description("How many pixels wide should the frame of the progress bar be"),
         DefaultValue(1.0f)]
        public float FrameWidth {
            get { return frameWidth; }
            set { frameWidth = value; }
        }

        private float frameWidth = 1.0f;





        [Category("ObjectListView"),
         Description("What color should the 'filled in' part of the progress bar be"),
         DefaultValue(typeof (Color), "BlueViolet")]
        public Color FillColor {
            get { return fillColor; }
            set { fillColor = value; }
        }

        private Color fillColor = Color.BlueViolet;




        [Category("ObjectListView"),
         Description("Use a gradient to fill the progress bar starting with this color"),
         DefaultValue(typeof (Color), "CornflowerBlue")]
        public Color GradientStartColor {
            get { return startColor; }
            set { startColor = value; }
        }

        private Color startColor = Color.CornflowerBlue;




        [Category("ObjectListView"),
         Description("Use a gradient to fill the progress bar ending with this color"),
         DefaultValue(typeof (Color), "DarkBlue")]
        public Color GradientEndColor {
            get { return endColor; }
            set { endColor = value; }
        }

        private Color endColor = Color.DarkBlue;




        [Category("Behavior"),
         Description("The progress bar will never be wider than this"),
         DefaultValue(100)]
        public int MaximumWidth {
            get { return maximumWidth; }
            set { maximumWidth = value; }
        }

        private int maximumWidth = 100;




        [Category("Behavior"),
         Description("The progress bar will never be taller than this"),
         DefaultValue(16)]
        public int MaximumHeight {
            get { return maximumHeight; }
            set { maximumHeight = value; }
        }

        private int maximumHeight = 16;




        [Category("Behavior"),
         Description("The minimum data value expected. Values less than this will given an empty bar"),
         DefaultValue(0.0)]
        public double MinimumValue {
            get { return minimumValue; }
            set { minimumValue = value; }
        }

        private double minimumValue = 0.0;




        [Category("Behavior"),
         Description("The maximum value for the range. Values greater than this will give a full bar"),
         DefaultValue(100.0)]
        public double MaximumValue {
            get { return maximumValue; }
            set { maximumValue = value; }
        }

        private double maximumValue = 100.0;

        #endregion

        #region Public Properties (non-IDE)




        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Pen Pen {
            get {
                if (pen == null && !FrameColor.IsEmpty)
                    return new Pen(FrameColor, FrameWidth);
                else
                    return pen;
            }
            set { pen = value; }
        }

        private Pen pen;




        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Brush Brush {
            get {
                if (brush == null && !FillColor.IsEmpty)
                    return new SolidBrush(FillColor);
                else
                    return brush;
            }
            set { brush = value; }
        }

        private Brush brush;




        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Brush BackgroundBrush {
            get {
                if (backgroundBrush == null && !BackgroundColor.IsEmpty)
                    return new SolidBrush(BackgroundColor);
                else
                    return backgroundBrush;
            }
            set { backgroundBrush = value; }
        }

        private Brush backgroundBrush;

        #endregion






        public void SetGradient(Color start, Color end) {
            GradientStartColor = start;
            GradientEndColor = end;
        }






        public override void Render(Graphics g, Rectangle r) {
            DrawBackground(g, r);

            r = ApplyCellPadding(r);

            Rectangle frameRect = Rectangle.Inflate(r, 0 - Padding, 0 - Padding);
            frameRect.Width = Math.Min(frameRect.Width, MaximumWidth);
            frameRect.Height = Math.Min(frameRect.Height, MaximumHeight);
            frameRect = AlignRectangle(r, frameRect);


            if (Aspect is not IConvertible convertable)
                return;
            double aspectValue = convertable.ToDouble(NumberFormatInfo.InvariantInfo);

            Rectangle fillRect = Rectangle.Inflate(frameRect, -1, -1);
            if (aspectValue <= MinimumValue)
                fillRect.Width = 0;
            else if (aspectValue < MaximumValue)
                fillRect.Width = (int) (fillRect.Width * (aspectValue - MinimumValue) / MaximumValue);


            if (UseStandardBar && ProgressBarRenderer.IsSupported && !IsPrinting) {
                ProgressBarRenderer.DrawHorizontalBar(g, frameRect);
                ProgressBarRenderer.DrawHorizontalChunks(g, fillRect);
            } else {
                g.FillRectangle(BackgroundBrush, frameRect);
                if (fillRect.Width > 0) {

                    fillRect.Width++;
                    fillRect.Height++;
                    if (GradientStartColor == Color.Empty)
                        g.FillRectangle(Brush, fillRect);
                    else {
                        using (LinearGradientBrush gradient = new LinearGradientBrush(frameRect, GradientStartColor, GradientEndColor, LinearGradientMode.Horizontal)) {
                            g.FillRectangle(gradient, fillRect);
                        }
                    }
                }
                g.DrawRectangle(Pen, frameRect);
            }
        }










        protected override Rectangle HandleGetEditRectangle(Graphics g, Rectangle cellBounds, OLVListItem item, int subItemIndex, Size preferredSize) {
            return CalculatePaddedAlignedBounds(g, cellBounds, preferredSize);
        }
    }









    [ToolboxItem(false)]
    public class ImagesRenderer : ImageRenderer {}





    public class MultiImageRenderer : BaseRenderer {



        public MultiImageRenderer()
            : base() {}








        public MultiImageRenderer(Object imageSelector, int maxImages, int minValue, int maxValue)
            : this() {
            ImageSelector = imageSelector;
            MaxNumberImages = maxImages;
            MinimumValue = minValue;
            MaximumValue = maxValue;
        }

        #region Configuration Properties




        [Category("Behavior"),
         Description("The index of the image that should be drawn"),
         DefaultValue(-1)]
        public int ImageIndex {
            get {
                if (imageSelector is Int32)
                    return (Int32) imageSelector;
                else
                    return -1;
            }
            set { imageSelector = value; }
        }




        [Category("Behavior"),
         Description("The index of the image that should be drawn"),
         DefaultValue(null)]
        public string ImageName {
            get { return imageSelector as String; }
            set { imageSelector = value; }
        }





        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Object ImageSelector {
            get { return imageSelector; }
            set { imageSelector = value; }
        }

        private Object imageSelector;




        [Category("Behavior"),
         Description("The maximum number of images that this renderer should draw"),
         DefaultValue(10)]
        public int MaxNumberImages {
            get { return maxNumberImages; }
            set { maxNumberImages = value; }
        }

        private int maxNumberImages = 10;




        [Category("Behavior"),
         Description("Values less than or equal to this will have 0 images drawn"),
         DefaultValue(0)]
        public int MinimumValue {
            get { return minimumValue; }
            set { minimumValue = value; }
        }

        private int minimumValue = 0;




        [Category("Behavior"),
         Description("Values greater than or equal to this will have MaxNumberImages images drawn"),
         DefaultValue(100)]
        public int MaximumValue {
            get { return maximumValue; }
            set { maximumValue = value; }
        }

        private int maximumValue = 100;

        #endregion






        public override void Render(Graphics g, Rectangle r) {
            DrawBackground(g, r);
            r = ApplyCellPadding(r);

            Image image = GetImage(ImageSelector);
            if (image == null)
                return;


            if (Aspect is not IConvertible convertable)
                return;
            double aspectValue = convertable.ToDouble(NumberFormatInfo.InvariantInfo);


            int numberOfImages;
            if (aspectValue <= MinimumValue)
                numberOfImages = 0;
            else if (aspectValue < MaximumValue)
                numberOfImages = 1 + (int) (MaxNumberImages * (aspectValue - MinimumValue) / MaximumValue);
            else
                numberOfImages = MaxNumberImages;


            int imageScaledWidth = image.Width;
            int imageScaledHeight = image.Height;
            if (r.Height < image.Height) {
                imageScaledWidth = (int) ((float) image.Width * (float) r.Height / (float) image.Height);
                imageScaledHeight = r.Height;
            }

            Rectangle imageBounds = r;
            imageBounds.Width = (MaxNumberImages * (imageScaledWidth + Spacing)) - Spacing;
            imageBounds.Height = imageScaledHeight;
            imageBounds = AlignRectangle(r, imageBounds);


            Rectangle singleImageRect = new Rectangle(imageBounds.X, imageBounds.Y, imageScaledWidth, imageScaledHeight);
            Color backgroundColor = GetBackgroundColor();
            for (int i = 0; i < numberOfImages; i++) {
                if (ListItem.Enabled) {
                    DrawImage(g, singleImageRect, ImageSelector);
                }  else
                    ControlPaint.DrawImageDisabled(g, image, singleImageRect.X, singleImageRect.Y, backgroundColor);
                singleImageRect.X += (imageScaledWidth + Spacing);
            }
        }
    }





    public class FlagRenderer : BaseRenderer {





        public void Add(Object key, Object imageSelector) {
            Int32 k2 = ((IConvertible) key).ToInt32(NumberFormatInfo.InvariantInfo);

            imageMap[k2] = imageSelector;
            keysInOrder.Remove(k2);
            keysInOrder.Add(k2);
        }






        public override void Render(Graphics g, Rectangle r) {
            DrawBackground(g, r);

            if (Aspect is not IConvertible convertable)
                return;

            r = ApplyCellPadding(r);

            Int32 v2 = convertable.ToInt32(NumberFormatInfo.InvariantInfo);
            ArrayList images = new ArrayList();
            foreach (Int32 key in keysInOrder) {
                if ((v2 & key) == key) {
                    Image image = GetImage(imageMap[key]);
                    if (image != null)
                        images.Add(image);
                }
            }
            if (images.Count > 0)
                DrawImages(g, r, images);
        }








        protected override void HandleHitTest(Graphics g, OlvListViewHitTestInfo hti, int x, int y) {
            if (Aspect is not IConvertible convertable)
                return;

            Int32 v2 = convertable.ToInt32(NumberFormatInfo.InvariantInfo);

            Point pt = Bounds.Location;
            foreach (Int32 key in keysInOrder) {
                if ((v2 & key) == key) {
                    Image image = GetImage(imageMap[key]);
                    if (image != null) {
                        Rectangle imageRect = new Rectangle(pt, image.Size);
                        if (imageRect.Contains(x, y)) {
                            hti.UserData = key;
                            return;
                        }
                        pt.X += (image.Width + Spacing);
                    }
                }
            }
        }

        private List<Int32> keysInOrder = new();
        private Dictionary<Int32, Object> imageMap = new();
    }












    public class DescribedTaskRenderer : BaseRenderer, IFilterAwareRenderer
    {
        private readonly StringFormat noWrapStringFormat;
        private readonly HighlightTextRenderer highlightTextRenderer = new();




        public DescribedTaskRenderer() {
            noWrapStringFormat = new StringFormat(StringFormatFlags.NoWrap);
            noWrapStringFormat.Trimming = StringTrimming.EllipsisCharacter;
            noWrapStringFormat.Alignment = StringAlignment.Near;
            noWrapStringFormat.LineAlignment = StringAlignment.Near;
            highlightTextRenderer.CellVerticalAlignment = StringAlignment.Near;
        }

        #region Configuration properties





        public override bool UseGdiTextRendering
        {
            get { return base.UseGdiTextRendering; }
            set
            {
                base.UseGdiTextRendering = value;
                highlightTextRenderer.UseGdiTextRendering = value;
            }
        }





        [Category("ObjectListView"),
         Description("The font that will be used to draw the title of the task"),
         DefaultValue(null)]
        public Font TitleFont {
            get { return titleFont; }
            set { titleFont = value; }
        }

        private Font titleFont;




        [Browsable(false)]
        public Font TitleFontOrDefault {
            get { return TitleFont ?? ListView.Font; }
        }






        [Category("ObjectListView"),
         Description("The color of the title"),
         DefaultValue(typeof (Color), "")]
        public Color TitleColor {
            get { return titleColor; }
            set { titleColor = value; }
        }

        private Color titleColor;




        [Browsable(false)]
        public Color TitleColorOrDefault {
            get {
                if (!ListItem.Enabled)
                    return SubItem.ForeColor;
                if (IsItemSelected || TitleColor.IsEmpty)
                    return GetForegroundColor();
                
                return TitleColor;
            }
        }





        [Category("ObjectListView"),
         Description("The font that will be used to draw the description of the task"),
         DefaultValue(null)]
        public Font DescriptionFont {
            get { return descriptionFont; }
            set { descriptionFont = value; }
        }

        private Font descriptionFont;




        [Browsable(false)]
        public Font DescriptionFontOrDefault {
            get { return DescriptionFont ?? ListView.Font; }
        }






        [Category("ObjectListView"),
         Description("The color of the description"),
         DefaultValue(typeof (Color), "")]
        public Color DescriptionColor {
            get { return descriptionColor; }
            set { descriptionColor = value; }
        }
        private Color descriptionColor = Color.Empty;




        [Browsable(false)]
        public Color DescriptionColorOrDefault {
            get {
                if (!ListItem.Enabled)
                    return SubItem.ForeColor;
                if (IsItemSelected && !ListView.UseTranslucentSelection)
                    return GetForegroundColor();
                return DescriptionColor.IsEmpty ? defaultDescriptionColor : DescriptionColor;
            }
        }
        private static Color defaultDescriptionColor = Color.FromArgb(45, 46, 49);




        [Category("ObjectListView"),
         Description("The number of pixels that that will be left between the image and the text"),
         DefaultValue(4)]
        public int ImageTextSpace
        {
            get { return imageTextSpace; }
            set { imageTextSpace = value; }
        }
        private int imageTextSpace = 4;




        [Category("ObjectListView"),
         Description("The number of pixels that that will be left between the title and the description"),
         DefaultValue(2)]
        public int TitleDescriptionSpace
        {
            get { return titleDescriptionSpace; }
            set { titleDescriptionSpace = value; }
        }
        private int titleDescriptionSpace = 2;




        [Category("ObjectListView"),
         Description("The name of the aspect of the model object that contains the task description"),
         DefaultValue(null)]
        public string DescriptionAspectName {
            get { return descriptionAspectName; }
            set { descriptionAspectName = value; }
        }
        private string descriptionAspectName;

        #endregion

        #region Text highlighting





        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public TextMatchFilter Filter
        {
            get { return highlightTextRenderer.Filter; }
            set { highlightTextRenderer.Filter = value; }
        }




        IModelFilter IFilterAwareRenderer.Filter {
            get { return Filter; }
            set { highlightTextRenderer.RegisterNewFilter(value); }
        }

        #endregion

        #region Calculating






        public virtual string GetDescription(object model) {
            if (String.IsNullOrEmpty(DescriptionAspectName))
                return String.Empty;

            if (descriptionGetter == null)
                descriptionGetter = new Munger(DescriptionAspectName);

            return descriptionGetter.GetValue(model) as string;
        }
        private Munger descriptionGetter;

        #endregion

        #region Rendering

        public override void ConfigureSubItem(DrawListViewSubItemEventArgs e, Rectangle cellBounds, object model) {
            base.ConfigureSubItem(e, cellBounds, model);
            highlightTextRenderer.ConfigureSubItem(e, cellBounds, model);
        }






        public override void Render(Graphics g, Rectangle r) {
            DrawBackground(g, r);
            r = ApplyCellPadding(r);
            DrawDescribedTask(g, r, GetText(), GetDescription(RowObject), GetImageSelector());
        }









        protected virtual void DrawDescribedTask(Graphics g, Rectangle r, string title, string description, object imageSelector) {




            Rectangle textBounds = r;
            if (imageSelector != null) {
                int imageWidth = DrawImage(g, r, imageSelector);
                int gapToText = imageWidth + ImageTextSpace;
                textBounds.X += gapToText;
                textBounds.Width -= gapToText;
            }


            if (!String.IsNullOrEmpty(title)) {
                using (SolidBrush b = new SolidBrush(TitleColorOrDefault)) {
                    highlightTextRenderer.CanWrap = false;
                    highlightTextRenderer.Font = TitleFontOrDefault;
                    highlightTextRenderer.TextBrush = b;
                    highlightTextRenderer.DrawText(g, textBounds, title);
                }


                SizeF size = g.MeasureString(title, TitleFontOrDefault, textBounds.Width, noWrapStringFormat);
                int pixelsToDescription = TitleDescriptionSpace + (int)size.Height;
                textBounds.Y += pixelsToDescription;
                textBounds.Height -= pixelsToDescription;
            }


            if (!String.IsNullOrEmpty(description)) {
                using (SolidBrush b = new SolidBrush(DescriptionColorOrDefault)) {
                    highlightTextRenderer.CanWrap = true;
                    highlightTextRenderer.Font = DescriptionFontOrDefault;
                    highlightTextRenderer.TextBrush = b;
                    highlightTextRenderer.DrawText(g, textBounds, description); 
                }
            }


        }

        #endregion

        #region Hit Testing








        protected override void HandleHitTest(Graphics g, OlvListViewHitTestInfo hti, int x, int y) {
            if (Bounds.Contains(x, y))
                hti.HitTestLocation = HitTestLocation.Text;
        }

        #endregion
    }




    public class ColumnButtonRenderer : BaseRenderer {

        #region Properties




        [Category("ObjectListView"),
        Description("How each button will be sized"),
        DefaultValue(OLVColumn.ButtonSizingMode.TextBounds)]
        public OLVColumn.ButtonSizingMode SizingMode
        {
            get { return sizingMode; }
            set { sizingMode = value; }
        }
        private OLVColumn.ButtonSizingMode sizingMode = OLVColumn.ButtonSizingMode.TextBounds;





        [Category("ObjectListView"),
        Description("The size of the button when the SizingMode is FixedBounds"),
        DefaultValue(null)]
        public Size? ButtonSize
        {
            get { return buttonSize; }
            set { buttonSize = value; }
        }
        private Size? buttonSize;




        [Category("ObjectListView"),
        Description("The extra space that surrounds the cell when the SizingMode is TextBounds")]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
        public Size? ButtonPadding
        {
            get { return buttonPadding; }
            set { buttonPadding = value; }
        }
        private Size? buttonPadding = new Size(10, 10);

        private Size ButtonPaddingOrDefault {
            get { return ButtonPadding ?? new Size(10, 10); }
        }






        [Category("ObjectListView"),
        Description("The maximum width that a button can occupy when the SizingMode is TextBounds"),
        DefaultValue(-1)]
        public int MaxButtonWidth
        {
            get { return maxButtonWidth; }
            set { maxButtonWidth = value; }
        }
        private int maxButtonWidth = -1;






        [Category("ObjectListView"),
         Description("The minimum width that a button can be when the SizingMode is TextBounds"),
         DefaultValue(-1)]
        public int MinButtonWidth {
            get { return minButtonWidth; }
            set { minButtonWidth = value; }
        }
        private int minButtonWidth = -1;

        #endregion

        #region Rendering







        protected override Size CalculateContentSize(Graphics g, Rectangle r) {
            if (SizingMode == OLVColumn.ButtonSizingMode.CellBounds)
                return r.Size;

            if (SizingMode == OLVColumn.ButtonSizingMode.FixedBounds)
                return ButtonSize ?? r.Size;


            Size textSize = CalculateTextSize(g, GetText(), r.Width);


            textSize.Height += ButtonPaddingOrDefault.Height * 2;
            textSize.Width += ButtonPaddingOrDefault.Width * 2;
            if (MaxButtonWidth != -1 && textSize.Width > MaxButtonWidth)
                textSize.Width = MaxButtonWidth;
            if (textSize.Width < MinButtonWidth)
                textSize.Width = MinButtonWidth;

            return textSize;
        }






        protected override void DrawImageAndText(Graphics g, Rectangle r) {
            TextFormatFlags textFormatFlags = TextFormatFlags.HorizontalCenter |
                                              TextFormatFlags.VerticalCenter |
                                              TextFormatFlags.EndEllipsis |
                                              TextFormatFlags.NoPadding |
                                              TextFormatFlags.SingleLine |
                                              TextFormatFlags.PreserveGraphicsTranslateTransform;
            if (ListView.RightToLeftLayout)
                textFormatFlags |= TextFormatFlags.RightToLeft;

            string buttonText = GetText();
            if (!String.IsNullOrEmpty(buttonText))
                ButtonRenderer.DrawButton(g, r, buttonText, Font, textFormatFlags, false, CalculatePushButtonState());
        }









        protected override void StandardHitTest(Graphics g, OlvListViewHitTestInfo hti, Rectangle bounds, int x, int y) {
            Rectangle r = ApplyCellPadding(bounds);
            if (r.Contains(x, y))
                hti.HitTestLocation = HitTestLocation.Button;
        }





        protected PushButtonState CalculatePushButtonState() {
            if (!ListItem.Enabled && !Column.EnableButtonWhenItemIsDisabled)
                return PushButtonState.Disabled;

            if (IsButtonHot)
                return ObjectListView.IsLeftMouseDown ? PushButtonState.Pressed : PushButtonState.Hot;

            return PushButtonState.Normal;
        }




        protected bool IsButtonHot {
            get {
                return IsCellHot && ListView.HotCellHitLocation == HitTestLocation.Button;
            }
        }

        #endregion
    }
}
