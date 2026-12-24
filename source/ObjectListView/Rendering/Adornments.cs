/*
 * Adornments - Adornments are the basis for overlays and decorations -- things that can be rendered over the top of a ListView
 *
 * Author: Phillip Piper
 * Date: 16/08/2009 1:02 AM
 *
 * Change log:
 * v2.6
 * 2012-08-18   JPP  - Correctly dispose of brush and pen resources
 * v2.3
 * 2009-09-22   JPP  - Added Wrap property to TextAdornment, to allow text wrapping to be disabled
 *                   - Added ShrinkToWidth property to ImageAdornment
 * 2009-08-17   JPP  - Initial version
 *
 * To do:
 * - Use IPointLocator rather than Corners
 * - Add RotationCenter property ratherr than always using middle center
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

using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace BrightIdeasSoftware
{



    public class GraphicAdornment
    {
        #region Public properties




        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public ContentAlignment AdornmentCorner {
            get { return adornmentCorner; }
            set { adornmentCorner = value; }
        }
        private ContentAlignment adornmentCorner = ContentAlignment.MiddleCenter;





        [Category("ObjectListView"),
         Description("How will the adornment be aligned"),
         DefaultValue(ContentAlignment.BottomRight),
         NotifyParentProperty(true)]
        public ContentAlignment Alignment {
            get { return alignment; }
            set { 
                alignment = value;
                ReferenceCorner = value;
                AdornmentCorner = value;
            }
        }
        private ContentAlignment alignment = ContentAlignment.BottomRight;




        [Category("ObjectListView"),
         Description("The offset by which the position of the adornment will be adjusted"),
         DefaultValue(typeof(Size), "0,0")]
        public Size Offset {
            get { return offset; }
            set { offset = value; }
        }
        private Size offset = new();




        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public ContentAlignment ReferenceCorner {
            get { return referenceCorner; }
            set { referenceCorner = value; }
        }
        private ContentAlignment referenceCorner = ContentAlignment.MiddleCenter;





        [Category("ObjectListView"),
         Description("The degree of rotation that will be applied to the adornment."),
         DefaultValue(0),
         NotifyParentProperty(true)]
        public int Rotation {
            get { return rotation; }
            set { rotation = value; }
        }
        private int rotation;





        [Category("ObjectListView"),
         Description("The transparency of this adornment. 0 is completely transparent, 255 is completely opaque."),
         DefaultValue(128)]
        public int Transparency {
            get { return transparency; }
            set { transparency = Math.Min(255, Math.Max(0, value)); }
        }
        private int transparency = 128;

        #endregion

        #region Calculations












        public virtual Point CalculateAlignedPosition(Point pt, Size size, ContentAlignment corner) {
            switch (corner) {
                case ContentAlignment.TopLeft:
                    return pt;
                case ContentAlignment.TopCenter:
                    return new Point(pt.X - (size.Width / 2), pt.Y);
                case ContentAlignment.TopRight:
                    return new Point(pt.X - size.Width, pt.Y);
                case ContentAlignment.MiddleLeft:
                    return new Point(pt.X, pt.Y - (size.Height / 2));
                case ContentAlignment.MiddleCenter:
                    return new Point(pt.X - (size.Width / 2), pt.Y - (size.Height / 2));
                case ContentAlignment.MiddleRight:
                    return new Point(pt.X - size.Width, pt.Y - (size.Height / 2));
                case ContentAlignment.BottomLeft:
                    return new Point(pt.X, pt.Y - size.Height);
                case ContentAlignment.BottomCenter:
                    return new Point(pt.X - (size.Width / 2), pt.Y - size.Height);
                case ContentAlignment.BottomRight:
                    return new Point(pt.X - size.Width, pt.Y - size.Height);
            }


            return pt;
        }








        public virtual Rectangle CreateAlignedRectangle(Rectangle r, Size sz) {
            return CreateAlignedRectangle(r, sz, ReferenceCorner, AdornmentCorner, Offset);
        }

















        public virtual Rectangle CreateAlignedRectangle(Rectangle r, Size sz,
            ContentAlignment corner, ContentAlignment referenceCorner, Size offset) {
            Point referencePt = CalculateCorner(r, referenceCorner);
            Point topLeft = CalculateAlignedPosition(referencePt, sz, corner);
            return new Rectangle(topLeft + offset, sz);
        }











        public virtual Point CalculateCorner(Rectangle r, ContentAlignment corner) {
            switch (corner) {
                case ContentAlignment.TopLeft:
                    return new Point(r.Left, r.Top);
                case ContentAlignment.TopCenter:
                    return new Point(r.X + (r.Width / 2), r.Top);
                case ContentAlignment.TopRight:
                    return new Point(r.Right, r.Top);
                case ContentAlignment.MiddleLeft:
                    return new Point(r.Left, r.Top + (r.Height / 2));
                case ContentAlignment.MiddleCenter:
                    return new Point(r.X + (r.Width / 2), r.Top + (r.Height  / 2));
                case ContentAlignment.MiddleRight:
                    return new Point(r.Right, r.Top + (r.Height / 2));
                case ContentAlignment.BottomLeft:
                    return new Point(r.Left, r.Bottom);
                case ContentAlignment.BottomCenter:
                    return new Point(r.X + (r.Width / 2), r.Bottom);
                case ContentAlignment.BottomRight:
                    return new Point(r.Right, r.Bottom);
            }
            

            return r.Location;
        }







        public virtual Rectangle CalculateItemBounds(OLVListItem item, OLVListSubItem subItem) {
            if (item == null)
                return Rectangle.Empty;

            if (subItem == null)
                return item.Bounds;
            
            return item.GetSubItemBounds(item.SubItems.IndexOf(subItem));
        }

        #endregion

        #region Commands






        protected virtual void ApplyRotation(Graphics g, Rectangle r) {
            if (Rotation == 0)
                return;


            g.ResetTransform();
            Matrix m = new Matrix();
            m.RotateAt(Rotation, new Point(r.Left + r.Width / 2, r.Top + r.Height / 2));
            g.Transform = m;
        }





        protected virtual void UnapplyRotation(Graphics g) {
            if (Rotation != 0)
                g.ResetTransform();
        }

        #endregion
    }




    public class ImageAdornment : GraphicAdornment
    {
        #region Public properties




        [Category("ObjectListView"),
         Description("The image that will be drawn"),
         DefaultValue(null),
         NotifyParentProperty(true)]
        public Image Image {
            get { return image; }
            set { image = value; }
        }
        private Image image;




        [Category("ObjectListView"),
         Description("Will the image be shrunk to fit within its width?"),
         DefaultValue(false)]
        public bool ShrinkToWidth {
            get { return shrinkToWidth; }
            set { shrinkToWidth = value; }
        }
        private bool shrinkToWidth;

        #endregion

        #region Commands






        public virtual void DrawImage(Graphics g, Rectangle r) {
            if (ShrinkToWidth)
                DrawScaledImage(g, r, Image, Transparency);
            else
                DrawImage(g, r, Image, Transparency); 
        }








        public virtual void DrawImage(Graphics g, Rectangle r, Image image, int transparency) {
            if (image != null)
                DrawImage(g, r, image, image.Size, transparency);
        }









        public virtual void DrawImage(Graphics g, Rectangle r, Image image, Size sz, int transparency) {
            if (image == null)
                return;

            Rectangle adornmentBounds = CreateAlignedRectangle(r, sz);
            try {
                ApplyRotation(g, adornmentBounds);
                DrawTransparentBitmap(g, adornmentBounds, image, transparency);
            }
            finally {
                UnapplyRotation(g);
            }
        }









        public virtual void DrawScaledImage(Graphics g, Rectangle r, Image image, int transparency) {
            if (image == null)
                return;



            Size size = image.Size;
            if (image.Width > r.Width) {
                float scaleRatio = (float)r.Width / (float)image.Width;
                size.Height = (int)((float)image.Height * scaleRatio);
                size.Width = r.Width - 1;
            }

            DrawImage(g, r, image, size, transparency);
        }








        protected virtual void DrawTransparentBitmap(Graphics g, Rectangle r, Image image, int transparency) {
            ImageAttributes imageAttributes = null;
            if (transparency != 255) {
                imageAttributes = new ImageAttributes();
                float a = (float)transparency / 255.0f;
                float[][] colorMatrixElements = {
                    new float[] {1,  0,  0,  0, 0},
                    new float[] {0,  1,  0,  0, 0},
                    new float[] {0,  0,  1,  0, 0},
                    new float[] {0,  0,  0,  a, 0},
                    new float[] {0,  0,  0,  0, 1}};

                imageAttributes.SetColorMatrix(new ColorMatrix(colorMatrixElements));
            }

            g.DrawImage(image,
               r,
               0, 0, image.Size.Width, image.Size.Height,
               GraphicsUnit.Pixel,
               imageAttributes);
        }

        #endregion
    }




    public class TextAdornment : GraphicAdornment
    {
        #region Public properties





        [Category("ObjectListView"),
         Description("The background color of the text"),
         DefaultValue(typeof(Color), "")]
        public Color BackColor {
            get { return backColor; }
            set { backColor = value; }
        }
        private Color backColor = Color.Empty;




        [Browsable(false)]
        public Brush BackgroundBrush {
            get {
                return new SolidBrush(Color.FromArgb(workingTransparency, BackColor));
            }
        }





        [Category("ObjectListView"),
         Description("The color of the border around the text"),
         DefaultValue(typeof(Color), "")]
        public Color BorderColor {
            get { return borderColor; }
            set { borderColor = value; }
        }
        private Color borderColor = Color.Empty;




        [Browsable(false)]
        public Pen BorderPen {
            get {
                return new Pen(Color.FromArgb(workingTransparency, BorderColor), BorderWidth);
            }
        }




        [Category("ObjectListView"),
         Description("The width of the border around the text"),
         DefaultValue(0.0f)]
        public float BorderWidth {
            get { return borderWidth; }
            set { borderWidth = value; }
        }
        private float borderWidth;





        [Category("ObjectListView"),
         Description("How rounded should the corners of the border be? 0 means no rounding."),
         DefaultValue(16.0f),
         NotifyParentProperty(true)]
        public float CornerRounding {
            get { return cornerRounding; }
            set { cornerRounding = value; }
        }
        private float cornerRounding = 16.0f;




        [Category("ObjectListView"),
         Description("The font that will be used to draw the text"),
         DefaultValue(null),
         NotifyParentProperty(true)]
        public Font Font {
            get { return font; }
            set { font = value; }
        }
        private Font font;




        [Browsable(false)]
        public Font FontOrDefault {
            get {
                return Font ?? new Font("Tahoma", 16);
            }
        }




        [Browsable(false)]
        public bool HasBackground {
            get {
                return BackColor != Color.Empty;
            }
        }




        [Browsable(false)]
        public bool HasBorder {
            get {
                return BorderColor != Color.Empty && BorderWidth > 0;
            }
        }





        [Category("ObjectListView"),
         Description("The maximum width the text (0 means no maximum). Text longer than this will wrap"),
         DefaultValue(0)]
        public int MaximumTextWidth {
            get { return maximumTextWidth; }
            set { maximumTextWidth = value; }
        }
        private int maximumTextWidth;




        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual StringFormat StringFormat {
            get {
                if (stringFormat == null) {
                    stringFormat = new StringFormat();
                    stringFormat.Alignment = StringAlignment.Center;
                    stringFormat.LineAlignment = StringAlignment.Center;
                    stringFormat.Trimming = StringTrimming.EllipsisCharacter;
                    if (!Wrap)
                        stringFormat.FormatFlags = StringFormatFlags.NoWrap;
                }
                return stringFormat; 
            }
            set { stringFormat = value; }
        }
        private StringFormat stringFormat;




        [Category("ObjectListView"),
         Description("The text that will be drawn over the top of the ListView"),
         DefaultValue(null),
         NotifyParentProperty(true),
         Localizable(true)]
        public string Text {
            get { return text; }
            set { text = value; }
        }
        private string text;




        [Browsable(false)]
        public Brush TextBrush {
            get {
                return new SolidBrush(Color.FromArgb(workingTransparency, TextColor));
            }
        }




        [Category("ObjectListView"),
         Description("The color of the text"),
         DefaultValue(typeof(Color), "DarkBlue"),
         NotifyParentProperty(true)]
        public Color TextColor {
            get { return textColor; }
            set { textColor = value; }
        }
        private Color textColor = Color.DarkBlue;




        [Category("ObjectListView"),
         Description("Will the text wrap?"),
         DefaultValue(true)]
        public bool Wrap {
            get { return wrap; }
            set { wrap = value; }
        }
        private bool wrap = true;

        #endregion

        #region Implementation







        public virtual void DrawText(Graphics g, Rectangle r) {
            DrawText(g, r, Text, Transparency);
        }








        public virtual void DrawText(Graphics g, Rectangle r, string s, int transparency) {
            if (String.IsNullOrEmpty(s))
                return;

            Rectangle textRect = CalculateTextBounds(g, r, s);
            DrawBorderedText(g, textRect, s, transparency);
        }








        protected virtual void DrawBorderedText(Graphics g, Rectangle textRect, string text, int transparency) {
            Rectangle borderRect = textRect;
            borderRect.Inflate((int)BorderWidth / 2, (int)BorderWidth / 2);
            borderRect.Y -= 1;

            try {
                ApplyRotation(g, textRect);
                using (GraphicsPath path = GetRoundedRect(borderRect, CornerRounding)) {
                    workingTransparency = transparency;
                    if (HasBackground) {
                        using (Brush b = BackgroundBrush)
                            g.FillPath(b, path);
                    }

                    using (Brush b = TextBrush)
                        g.DrawString(text, FontOrDefault, b, textRect, StringFormat);

                    if (HasBorder) {
                        using (Pen p = BorderPen)
                            g.DrawPath(p, path);
                    }
                }
            }
            finally {
                UnapplyRotation(g);
            }
        }








        protected virtual Rectangle CalculateTextBounds(Graphics g, Rectangle r, string s) {
            int maxWidth = MaximumTextWidth <= 0 ? r.Width : MaximumTextWidth;
            SizeF sizeF = g.MeasureString(s, FontOrDefault, maxWidth, StringFormat);
            Size size = new Size(1 + (int)sizeF.Width, 1 + (int)sizeF.Height);
            return CreateAlignedRectangle(r, size);
        }









        protected virtual GraphicsPath GetRoundedRect(Rectangle rect, float diameter) {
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

        private int workingTransparency;
    }
}
