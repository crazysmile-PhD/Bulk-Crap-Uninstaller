/*
 * Decorations - Images, text or other things that can be rendered onto an ObjectListView
 *
 * Author: Phillip Piper
 * Date: 19/08/2009 10:56 PM
 *
 * Change log:
 * 2011-04-04   JPP  - Added ability to have a gradient background on BorderDecoration
 * v2.4
 * 2010-04-15   JPP  - Tweaked LightBoxDecoration a little
 * v2.3
 * 2009-09-23   JPP  - Added LeftColumn and RightColumn to RowBorderDecoration
 * 2009-08-23   JPP  - Added LightBoxDecoration
 * 2009-08-19   JPP  - Initial version. Separated from Overlays.cs
 *
 * To do:
 *
 * Copyright (C) 2009-2014 Phillip Piper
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

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace BrightIdeasSoftware
{




    public interface IDecoration : IOverlay
    {



        OLVListItem ListItem { get; set; }




        OLVListSubItem SubItem { get; set; }
    }




    public class AbstractDecoration : IDecoration
    {
        #region IDecoration Members




        public OLVListItem ListItem {
            get { return listItem; }
            set { listItem = value; }
        }
        private OLVListItem listItem;




        public OLVListSubItem SubItem {
            get { return subItem; }
            set { subItem = value; }
        }
        private OLVListSubItem subItem;

        #endregion

        #region Public properties




        public Rectangle RowBounds {
            get {
                if (ListItem == null)
                    return Rectangle.Empty;
                else
                    return ListItem.Bounds;
            }
        }




        public Rectangle CellBounds {
            get {
                if (ListItem == null || SubItem == null)
                    return Rectangle.Empty;
                else
                    return ListItem.GetSubItemBounds(ListItem.SubItems.IndexOf(SubItem));
            }
        }

        #endregion

        #region IOverlay Members







        public virtual void Draw(ObjectListView olv, Graphics g, Rectangle r) {
        }

        #endregion
    }







    public class TintedColumnDecoration : AbstractDecoration
    {
        #region Constructors




        public TintedColumnDecoration() {
            Tint = Color.FromArgb(15, Color.Blue);
        }





        public TintedColumnDecoration(OLVColumn column)
            : this() {
            ColumnToTint = column;
        }

        #endregion

        #region Properties




        public OLVColumn ColumnToTint {
            get { return columnToTint; }
            set { columnToTint = value; }
        }
        private OLVColumn columnToTint;




        public Color Tint {
            get { return tint; }
            set {
                if (tint == value)
                    return;

                if (tintBrush != null) {
                    tintBrush.Dispose();
                    tintBrush = null;
                }

                tint = value;
                tintBrush = new SolidBrush(tint);
            }
        }
        private Color tint;
        private SolidBrush tintBrush;

        #endregion

        #region IOverlay Members













        public override void Draw(ObjectListView olv, Graphics g, Rectangle r) {

            if (olv.View != View.Details)
                return;

            if (olv.GetItemCount() == 0)
                return;

            OLVColumn column = ColumnToTint ?? olv.SelectedColumn;
            if (column == null)
                return;

            Point sides = NativeMethods.GetScrolledColumnSides(olv, column.Index);
            if (sides.X == -1)
                return;

            Rectangle columnBounds = new Rectangle(sides.X, r.Top, sides.Y - sides.X, r.Bottom);


            OLVListItem lastItem = olv.GetLastItemInDisplayOrder();
            if (lastItem != null) {
                Rectangle lastItemBounds = lastItem.Bounds;
                if (!lastItemBounds.IsEmpty && lastItemBounds.Bottom < columnBounds.Bottom)
                    columnBounds.Height = lastItemBounds.Bottom - columnBounds.Top;
            }
            g.FillRectangle(tintBrush, columnBounds);
        }

        #endregion
    }





    public class BorderDecoration : AbstractDecoration
    {
        #region Constructors




        public BorderDecoration()
            : this(new Pen(Color.FromArgb(64, Color.Blue), 1)) {
        }





        public BorderDecoration(Pen borderPen) {
            BorderPen = borderPen;
        }






        public BorderDecoration(Pen borderPen, Brush fill) {
            BorderPen = borderPen;
            FillBrush = fill;
        }

        #endregion

        #region Properties




        public Pen BorderPen {
            get { return borderPen; }
            set { borderPen = value; }
        }
        private Pen borderPen;





        public Size BoundsPadding {
            get { return boundsPadding; }
            set { boundsPadding = value; }
        }
        private Size boundsPadding = new(-1, 2);





        public float CornerRounding {
            get { return cornerRounding; }
            set { cornerRounding = value; }
        }
        private float cornerRounding = 16.0f;





        public Brush FillBrush {
            get { return fillBrush; }
            set { fillBrush = value; }
        }
        private Brush fillBrush = new SolidBrush(Color.FromArgb(64, Color.Blue));





        public Color? FillGradientFrom {
            get { return fillGradientFrom; }
            set { fillGradientFrom = value; }
        }
        private Color? fillGradientFrom;





        public Color? FillGradientTo {
            get { return fillGradientTo; }
            set { fillGradientTo = value; }
        }
        private Color? fillGradientTo;




        public LinearGradientMode FillGradientMode {
            get { return fillGradientMode; }
            set { fillGradientMode = value; }
        }
        private LinearGradientMode fillGradientMode = LinearGradientMode.Vertical;

        #endregion

        #region IOverlay Members







        public override void Draw(ObjectListView olv, Graphics g, Rectangle r) {
            Rectangle bounds = CalculateBounds();
            if (!bounds.IsEmpty)
                DrawFilledBorder(g, bounds);
        }
        
        #endregion

        #region Subclass responsibility





        protected virtual Rectangle CalculateBounds() {
            return Rectangle.Empty;
        }

        #endregion

        #region Implementation utlities






        protected void DrawFilledBorder(Graphics g, Rectangle bounds) {
            bounds.Inflate(BoundsPadding);
            GraphicsPath path = GetRoundedRect(bounds, CornerRounding);
            if (FillGradientFrom != null && FillGradientTo != null) {
                if (FillBrush != null)
                    FillBrush.Dispose();
                FillBrush = new LinearGradientBrush(bounds, FillGradientFrom.Value, FillGradientTo.Value, FillGradientMode);
            }
            if (FillBrush != null)
                g.FillPath(FillBrush, path);
            if (BorderPen != null)
                g.DrawPath(BorderPen, path);
        }







        protected GraphicsPath GetRoundedRect(RectangleF rect, float diameter) {
            GraphicsPath path = new GraphicsPath();

            if (diameter <= 0.0f) {
                path.AddRectangle(rect);
            } else {
                RectangleF arc = new RectangleF(rect.X, rect.Y, diameter, diameter);
                path.AddArc(arc, 180, 90);
                arc.X = rect.Right - diameter;
                path.AddArc(arc, 270, 90);
                arc.Y = rect.Bottom - diameter;
                path.AddArc(arc, 0, 90);
                arc.X = rect.Left;
                path.AddArc(arc, 90, 90);
                path.CloseFigure();
            }

            return path;
        }

        #endregion
    }




    public class RowBorderDecoration : BorderDecoration
    {



        public int LeftColumn {
            get { return leftColumn; }
            set { leftColumn = value; }
        }
        private int leftColumn = -1;




        public int RightColumn {
            get { return rightColumn; }
            set { rightColumn = value; }
        }
        private int rightColumn = -1;





        protected override Rectangle CalculateBounds() {
            Rectangle bounds = RowBounds;
            if (ListItem == null)
                return bounds;

            if (LeftColumn >= 0) {
                Rectangle leftCellBounds = ListItem.GetSubItemBounds(LeftColumn);
                if (!leftCellBounds.IsEmpty) {
                    bounds.Width = bounds.Right - leftCellBounds.Left;
                    bounds.X = leftCellBounds.Left;
                }
            }

            if (RightColumn >= 0) {
                Rectangle rightCellBounds = ListItem.GetSubItemBounds(RightColumn);
                if (!rightCellBounds.IsEmpty) {
                    bounds.Width = rightCellBounds.Right - bounds.Left;
                }
            }

            return bounds;
        }
    }




    public class CellBorderDecoration : BorderDecoration
    {




        protected override Rectangle CalculateBounds() {
            return CellBounds;
        }
    }





    public class EditingCellBorderDecoration : BorderDecoration
    {
        #region Life and death




        public EditingCellBorderDecoration() {
            FillBrush = null;
            BorderPen = new Pen(Color.DarkBlue, 2);
            CornerRounding = 8;
            BoundsPadding = new Size(10, 8);

        }





        public EditingCellBorderDecoration(bool useLightBox) : this()
        {
            UseLightbox = useLightBox;
        }

        #endregion 

        #region Configuration properties







        public bool UseLightbox {
            get { return useLightbox; }
            set {
                if (useLightbox == value)
                    return;
                useLightbox = value;
                if (useLightbox) {
                    if (FillBrush == null)
                        FillBrush = new SolidBrush(Color.FromArgb(64, Color.Black));
                }
            }
        }
        private bool useLightbox;

        #endregion

        #region Implementation







        public override void Draw(ObjectListView olv, Graphics g, Rectangle r) {
            if (!olv.IsCellEditing) 
                return;

            Rectangle bounds = olv.CellEditor.Bounds;
            if (bounds.IsEmpty)
                return;

            bounds.Inflate(BoundsPadding);
            GraphicsPath path = GetRoundedRect(bounds, CornerRounding);
            if (FillBrush != null) {
                if (UseLightbox) {
                    using (Region newClip = new Region(r)) {
                        newClip.Exclude(path);
                        Region originalClip = g.Clip;
                        g.Clip = newClip;
                        g.FillRectangle(FillBrush, r);
                        g.Clip = originalClip;
                    }
                } else {
                    g.FillPath(FillBrush, path);
                }
            }
            if (BorderPen != null)
                g.DrawPath(BorderPen, path);
        }

        #endregion
    }







    public class LightBoxDecoration : BorderDecoration
    {



        public LightBoxDecoration() {
            BoundsPadding = new Size(-1, 4);
            CornerRounding = 8.0f;
            FillBrush = new SolidBrush(Color.FromArgb(72, Color.Black));
        }








        public override void Draw(ObjectListView olv, Graphics g, Rectangle r) {
            if (!r.Contains(olv.PointToClient(Cursor.Position)))
                return;

            Rectangle bounds = RowBounds;
            if (bounds.IsEmpty) {
                if (olv.View == View.Tile)
                    g.FillRectangle(FillBrush, r);
                return;
            }

            using (Region newClip = new Region(r)) {
                bounds.Inflate(BoundsPadding);
                newClip.Exclude(GetRoundedRect(bounds, CornerRounding));
                Region originalClip = g.Clip;
                g.Clip = newClip;
                g.FillRectangle(FillBrush, r);
                g.Clip = originalClip;
            }
        }
    }




    public class ImageDecoration : ImageAdornment, IDecoration
    {
        #region Constructors




        public ImageDecoration() {
            Alignment = ContentAlignment.MiddleRight;
        }





        public ImageDecoration(Image image)
            : this() {
            Image = image;
        }






        public ImageDecoration(Image image, int transparency)
            : this() {
            Image = image;
            Transparency = transparency;
        }






        public ImageDecoration(Image image, ContentAlignment alignment)
            : this() {
            Image = image;
            Alignment = alignment;
        }







        public ImageDecoration(Image image, int transparency, ContentAlignment alignment)
            : this() {
            Image = image;
            Transparency = transparency;
            Alignment = alignment;
        }

        #endregion

        #region IDecoration Members




        public OLVListItem ListItem {
            get { return listItem; }
            set { listItem = value; }
        }
        private OLVListItem listItem;




        public OLVListSubItem SubItem {
            get { return subItem; }
            set { subItem = value; }
        }
        private OLVListSubItem subItem;

        #endregion

        #region Commands







        public virtual void Draw(ObjectListView olv, Graphics g, Rectangle r) {
            DrawImage(g, CalculateItemBounds(ListItem, SubItem));
        }

        #endregion
    }




    public class TextDecoration : TextAdornment, IDecoration
    {
        #region Constructors




        public TextDecoration() {
            Alignment = ContentAlignment.MiddleRight;
        }





        public TextDecoration(string text)
            : this() {
            Text = text;
        }
        





        public TextDecoration(string text, int transparency)
            : this() {
            Text = text;
            Transparency = transparency;
        }






        public TextDecoration(string text, ContentAlignment alignment)
            : this() {
            Text = text;
            Alignment = alignment;
        }







        public TextDecoration(string text, int transparency, ContentAlignment alignment)
            : this() {
            Text = text;
            Transparency = transparency;
            Alignment = alignment;
        }

        #endregion

        #region IDecoration Members




        public OLVListItem ListItem {
            get { return listItem; }
            set { listItem = value; }
        }
        private OLVListItem listItem;




        public OLVListSubItem SubItem {
            get { return subItem; }
            set { subItem = value; }
        }
        private OLVListSubItem subItem;


        #endregion

        #region Commands







        public virtual void Draw(ObjectListView olv, Graphics g, Rectangle r) {
            DrawText(g, CalculateItemBounds(ListItem, SubItem));
        }

        #endregion
    }
}
