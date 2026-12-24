/*
 * Styles - A style is a group of formatting attributes that can be applied to a row or a cell
 *
 * Author: Phillip Piper
 * Date: 29/07/2009 23:09
 *
 * Change log:
 * v2.4
 * 2010-03-23  JPP  - Added HeaderFormatStyle and support
 * v2.3
 * 2009-08-15  JPP  - Added Decoration and Overlay properties to HotItemStyle
 * 2009-07-29  JPP  - Initial version
 *
 * To do:
 * - These should be more generally available. It should be possible to do something like this:
 *       this.olv.GetItem(i).Style = new ItemStyle();
 *       this.olv.GetItem(i).GetSubItem(j).Style = new CellStyle();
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

using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;

namespace BrightIdeasSoftware
{



    public interface IItemStyle
    {



        Font Font { get; set; }




        FontStyle FontStyle { get; set; }




        Color ForeColor { get; set; }




        Color BackColor { get; set; }
    }




    public class SimpleItemStyle : Component, IItemStyle
    {



        [DefaultValue(null)]
        public Font Font
        {
            get { return font; }
            set { font = value; }
        }

        private Font font;




        [DefaultValue(FontStyle.Regular)]
        public FontStyle FontStyle
        {
            get { return fontStyle; }
            set { fontStyle = value; }
        }

        private FontStyle fontStyle;




        [DefaultValue(typeof (Color), "")]
        public Color ForeColor
        {
            get { return foreColor; }
            set { foreColor = value; }
        }

        private Color foreColor;




        [DefaultValue(typeof (Color), "")]
        public Color BackColor
        {
            get { return backColor; }
            set { backColor = value; }
        }

        private Color backColor;
    }






    public class HotItemStyle : SimpleItemStyle
    {



        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public IOverlay Overlay {
            get { return overlay; }
            set { overlay = value; }
        }
        private IOverlay overlay;






        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public IDecoration Decoration {
            get { return decoration; }
            set { decoration = value; }
        }
        private IDecoration decoration;
    }




    [TypeConverter(typeof(ExpandableObjectConverter))]
    public class CellStyle : IItemStyle
    {



        public Font Font {
            get { return font; }
            set { font = value; }
        }
        private Font font;




        [DefaultValue(FontStyle.Regular)]
        public FontStyle FontStyle {
            get { return fontStyle; }
            set { fontStyle = value; }
        }
        private FontStyle fontStyle;




        [DefaultValue(typeof(Color), "")]
        public Color ForeColor {
            get { return foreColor; }
            set { foreColor = value; }
        }
        private Color foreColor;




        [DefaultValue(typeof(Color), "")]
        public Color BackColor {
            get { return backColor; }
            set { backColor = value; }
        }
        private Color backColor;
    }




    public class HyperlinkStyle : Component
    {



        public HyperlinkStyle() {
            Normal = new CellStyle();
            Normal.ForeColor = Color.Blue;
            Over = new CellStyle();
            Over.FontStyle = FontStyle.Underline;
            Visited = new CellStyle();
            Visited.ForeColor = Color.Purple;
            OverCursor = Cursors.Hand;
        }




        [Category("Appearance"),
         Description("How should hyperlinks be drawn")]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
        public CellStyle Normal
        {
            get { return normalStyle; }
            set { normalStyle = value; }
        }
        private CellStyle normalStyle;




        [Category("Appearance"),
         Description("How should hyperlinks be drawn when the mouse is over them?")]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
        public CellStyle Over
        {
            get { return overStyle; }
            set { overStyle = value; }
        }
        private CellStyle overStyle;




        [Category("Appearance"),
         Description("How should hyperlinks be drawn after they have been clicked")]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
        public CellStyle Visited
        {
            get { return visitedStyle; }
            set { visitedStyle = value; }
        }
        private CellStyle visitedStyle;




        [Category("Appearance"),
         Description("What cursor should be shown when the mouse is over a link?")]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
        public Cursor OverCursor
        {
            get { return overCursor; }
            set { overCursor = value; }
        }
        private Cursor overCursor;
    }





    [TypeConverter(typeof(ExpandableObjectConverter))]
    public class HeaderStateStyle
    {



        [DefaultValue(null)]
        public Font Font {
            get { return font; }
            set { font = value; }
        }
        private Font font;




        [DefaultValue(typeof(Color), "")]
        public Color ForeColor {
            get { return foreColor; }
            set { foreColor = value; }
        }
        private Color foreColor;




        [DefaultValue(typeof(Color), "")]
        public Color BackColor {
            get { return backColor; }
            set { backColor = value; }
        }
        private Color backColor;




        [DefaultValue(typeof(Color), "")]
        public Color FrameColor {
            get { return frameColor; }
            set { frameColor = value; }
        }
        private Color frameColor;




        [DefaultValue(0.0f)]
        public float FrameWidth {
            get { return frameWidth; }
            set { frameWidth = value; }
        }
        private float frameWidth;
    }




    public class HeaderFormatStyle : Component
    {



        public HeaderFormatStyle() {
            Hot = new HeaderStateStyle();
            Normal = new HeaderStateStyle();
            Pressed = new HeaderStateStyle();
        }




        [Category("Appearance"),
         Description("How should the header be drawn when the mouse is over it?")]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
        public HeaderStateStyle Hot
        {
            get { return hotStyle; }
            set { hotStyle = value; }
        }
        private HeaderStateStyle hotStyle;




        [Category("Appearance"),
         Description("How should a column header normally be drawn")]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
        public HeaderStateStyle Normal
        {
            get { return normalStyle; }
            set { normalStyle = value; }
        }
        private HeaderStateStyle normalStyle;




        [Category("Appearance"),
         Description("How should a column header be drawn when it is pressed")]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
        public HeaderStateStyle Pressed
        {
            get { return pressedStyle; }
            set { pressedStyle = value; }
        }
        private HeaderStateStyle pressedStyle;





        public void SetFont(Font font) {
            Normal.Font = font;
            Hot.Font = font;
            Pressed.Font = font;
        }





        public void SetForeColor(Color color) {
            Normal.ForeColor = color;
            Hot.ForeColor = color;
            Pressed.ForeColor = color;
        }





        public void SetBackColor(Color color) {
            Normal.BackColor = color;
            Hot.BackColor = color;
            Pressed.BackColor = color;
        }
    }
}
