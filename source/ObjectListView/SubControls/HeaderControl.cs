/*
 * HeaderControl - A limited implementation of HeaderControl
 *
 * Author: Phillip Piper
 * Date: 25/11/2008 17:15 
 *
 * Change log:
 * 2015-06-12  JPP  - Use HeaderTextAlignOrDefault instead of HeaderTextAlign
 * 2014-09-07  JPP  - Added ability to have checkboxes in headers
 * 
 * 2011-05-11  JPP  - Fixed bug that prevented columns from being resized in IDE Designer
 *                    by dragging the column divider
 * 2011-04-12  JPP  - Added ability to draw filter indicator in a column's header
 * v2.4.1
 * 2010-08-23  JPP  - Added ability to draw header vertically (thanks to Mark Fenwick)
 *                  - Uses OLVColumn.HeaderTextAlign to decide how to align the column's header
 * 2010-08-08  JPP  - Added ability to have image in header
 * v2.4
 * 2010-03-22  JPP  - Draw header using header styles
 * 2009-10-30  JPP  - Plugged GDI resource leak, where font handles were created during custom
 *                    drawing, but never destroyed
 * v2.3
 * 2009-10-03  JPP  - Handle when ListView.HeaderFormatStyle is None
 * 2009-08-24  JPP  - Handle the header being destroyed
 * v2.2.1
 * 2009-08-16  JPP  - Correctly handle header themes
 * 2009-08-15  JPP  - Added formatting capabilities: font, color, word wrap
 * v2.2
 * 2009-06-01  JPP  - Use ToolTipControl
 * 2009-05-10  JPP  - Removed all unsafe code
 * 2008-11-25  JPP  - Initial version
 *
 * TO DO:
 * - Put drawing code into header style object, so that it can be easily customized.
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
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Windows.Forms.VisualStyles;
using System.Drawing.Drawing2D;
using BrightIdeasSoftware.Properties;

namespace BrightIdeasSoftware {





    public class HeaderControl : NativeWindow {




        public HeaderControl(ObjectListView olv) {
            ListView = olv;
            AssignHandle(NativeMethods.GetHeaderControl(olv));
        }

        #region Properties






        public int ColumnIndexUnderCursor {
            get {
                Point pt = ScrolledCursorPosition;
                return NativeMethods.GetColumnUnderPoint(Handle, pt);
            }
        }











        public new IntPtr Handle {
            get { return NativeMethods.GetHeaderControl(ListView); }
        }








        [Obsolete("Use HeaderStyle.Hot.FontStyle instead")]
        public FontStyle HotFontStyle {
            get { return FontStyle.Regular; }
            set { }
        }




        protected int GetColumnCheckBoxUnderCursor() {
            Point pt = ScrolledCursorPosition;

            int columnIndex = NativeMethods.GetColumnUnderPoint(Handle, pt);
            return IsPointOverHeaderCheckBox(columnIndex, pt) ? columnIndex : -1;
        }




        public Rectangle ClientRectangle {
            get {
                Rectangle r = new Rectangle();
                NativeMethods.GetClientRect(Handle, ref r);
                return r;
            }
        }







        protected bool IsPointOverHeaderCheckBox(int columnIndex, Point pt) {
            if (columnIndex < 0 || columnIndex >= ListView.Columns.Count)
                return false;

            OLVColumn column = ListView.GetColumn(columnIndex);
            if (!HasCheckBox(column))
                return false;

            Rectangle r = GetCheckBoxBounds(column);
            r.Inflate(1, 1);
            return r.Contains(pt);
        }





        protected bool IsCursorOverLockedDivider {
            get {
                Point pt = ScrolledCursorPosition;
                int dividerIndex = NativeMethods.GetDividerUnderPoint(Handle, pt);
                if (dividerIndex >= 0 && dividerIndex < ListView.Columns.Count) {
                    OLVColumn column = ListView.GetColumn(dividerIndex);
                    return column.IsFixedWidth || column.FillsFreeSpace;
                } else
                    return false;
            }
        }

        private Point ScrolledCursorPosition {
            get {
                Point pt = ListView.PointToClient(Cursor.Position);
                pt.X += ListView.LowLevelScrollPosition.X;
                return pt;
            }
        }




        protected ObjectListView ListView {
            get { return listView; }
            set { listView = value; }
        }

        private ObjectListView listView;




        public int MaximumHeight
        {
            get { return ListView.HeaderMaximumHeight; }
        }




        public int MinimumHeight
        {
            get { return ListView.HeaderMinimumHeight; }
        }




        public ToolTipControl ToolTip {
            get {
                if (toolTip == null) {
                    CreateToolTip();
                }
                return toolTip;
            }
            protected set { toolTip = value; }
        }

        private ToolTipControl toolTip;





        public bool WordWrap {
            get { return wordWrap; }
            set { wordWrap = value; }
        }

        private bool wordWrap;
        
        #endregion

        #region Commands





        protected int CalculateHeight(Graphics g) {
            TextFormatFlags flags = TextFormatFlags;
            int columnUnderCursor = ColumnIndexUnderCursor;
            float height = MinimumHeight;
            for (int i = 0; i < ListView.Columns.Count; i++) {
                OLVColumn column = ListView.GetColumn(i);
                height = Math.Max(height, CalculateColumnHeight(g, column, flags, columnUnderCursor == i, i));
            }
            return MaximumHeight == -1 ? (int) height : Math.Min(MaximumHeight, (int) height);
        }

        private float CalculateColumnHeight(Graphics g, OLVColumn column, TextFormatFlags flags, bool isHot, int i) {
            Font f = CalculateFont(column, isHot, false);
            if (column.IsHeaderVertical)
                return TextRenderer.MeasureText(g, column.Text, f, new Size(10000, 10000), flags).Width;

            const int fudge = 9;
            if (!WordWrap)
                return f.Height + fudge;

            Rectangle r = GetHeaderDrawRect(i);
            if (HasNonThemedSortIndicator(column))
                r.Width -= 16;
            if (column.HasHeaderImage)
                r.Width -= column.ImageList.ImageSize.Width + 3;
            if (HasFilterIndicator(column))
                r.Width -= CalculateFilterIndicatorWidth(r);
            if (HasCheckBox(column))
                r.Width -= CalculateCheckBoxBounds(g, r).Width;
            SizeF size = TextRenderer.MeasureText(g, column.Text, f, new Size(r.Width, 100), flags);
            return size.Height + fudge;
        }






        public Rectangle GetCheckBoxBounds(OLVColumn column) {
            Rectangle r = GetHeaderDrawRect(column.Index);

            using (Graphics g = ListView.CreateGraphics())
                return CalculateCheckBoxBounds(g, r);
        }






        public bool HasCheckBox(OLVColumn column) {
            return column.HeaderCheckBox || column.HeaderTriStateCheckBox;
        }






        protected bool HasSortIndicator(OLVColumn column) {
            if (!ListView.ShowSortIndicators)
                return false;
            return column == ListView.LastSortColumn && ListView.LastSortOrder != SortOrder.None;
        }






        protected bool HasFilterIndicator(OLVColumn column) {
            return (ListView.UseFiltering && ListView.UseFilterIndicator && column.HasFilterIndicator);
        }






        protected bool HasNonThemedSortIndicator(OLVColumn column) {
            if (!ListView.ShowSortIndicators)
                return false;
            if (VisualStyleRenderer.IsSupported)
                return !VisualStyleRenderer.IsElementDefined(VisualStyleElement.Header.SortArrow.SortedUp) &&
                    HasSortIndicator(column);
            else
                return HasSortIndicator(column);
        }






        public Rectangle GetItemRect(int itemIndex) {
            const int HDM_FIRST = 0x1200;
            const int HDM_GETITEMRECT = HDM_FIRST + 7;
            NativeMethods.RECT r = new NativeMethods.RECT();
            NativeMethods.SendMessageRECT(Handle, HDM_GETITEMRECT, itemIndex, ref r);
            return Rectangle.FromLTRB(r.left, r.top, r.right, r.bottom);
        }






        public Rectangle GetHeaderDrawRect(int itemIndex) {
            Rectangle r = GetItemRect(itemIndex);


            r.Inflate(-3, 0);
            r.Y -= 2;

            return r;
        }




        public void Invalidate() {
            NativeMethods.InvalidateRect(Handle, 0, true);
        }




        public void Invalidate(OLVColumn column) {
            NativeMethods.InvalidateRect(Handle, 0, true);
        }

        #endregion

        #region Tooltip




        protected virtual void CreateToolTip() {
            ToolTip = new ToolTipControl();
            ToolTip.Create(Handle);
            ToolTip.AddTool(this);
            ToolTip.Showing += new EventHandler<ToolTipShowingEventArgs>(ListView.HeaderToolTipShowingCallback);
        }

        #endregion

        #region Windows messaging





        protected override void WndProc(ref Message m) {
            const int WM_DESTROY = 2;
            const int WM_SETCURSOR = 0x20;
            const int WM_NOTIFY = 0x4E;
            const int WM_MOUSEMOVE = 0x200;
            const int WM_LBUTTONDOWN = 0x201;
            const int WM_LBUTTONUP = 0x202;
            const int WM_MOUSELEAVE = 675;
            const int HDM_FIRST = 0x1200;
            const int HDM_LAYOUT = (HDM_FIRST + 5);



            switch (m.Msg) {
                case WM_SETCURSOR:
                    if (!HandleSetCursor(ref m))
                        return;
                    break;

                case WM_NOTIFY:
                    if (!HandleNotify(ref m))
                        return;
                    break;

                case WM_MOUSEMOVE:
                    if (!HandleMouseMove(ref m))
                        return;
                    break;

                case WM_MOUSELEAVE:
                    if (!HandleMouseLeave(ref m))
                        return;
                    break;

                case HDM_LAYOUT:
                    if (!HandleLayout(ref m))
                        return;
                    break;

                case WM_DESTROY:
                    if (!HandleDestroy(ref m))
                        return;
                    break;

                case WM_LBUTTONDOWN:
                    if (!HandleLButtonDown(ref m))
                        return;
                    break;

                case WM_LBUTTONUP:
                    if (!HandleLButtonUp(ref m))
                        return;
                    break;
            }

            base.WndProc(ref m);
        }

        private bool HandleReflectNotify(ref Message m)
        {
            NativeMethods.NMHDR nmhdr = (NativeMethods.NMHDR)m.GetLParam(typeof(NativeMethods.NMHDR));
            System.Diagnostics.Debug.WriteLine(String.Format("rn: {0}", nmhdr.code));
            return true;
        }






        protected bool HandleLButtonDown(ref Message m)
        {

            columnIndexCheckBoxMouseDown = GetColumnCheckBoxUnderCursor();
            if (columnIndexCheckBoxMouseDown < 0)
                return true;


            Invalidate();



            m.Result = (IntPtr)1;
            return false;
        }

        private int columnIndexCheckBoxMouseDown = -1;






        protected bool HandleLButtonUp(ref Message m) {



            if (columnIndexCheckBoxMouseDown < 0)
                return true;


            if (columnIndexCheckBoxMouseDown != GetColumnCheckBoxUnderCursor())
                return true;


            OLVColumn column = ListView.GetColumn(columnIndexCheckBoxMouseDown);
            ListView.ToggleHeaderCheckBox(column);

            return true;
        }






        protected bool HandleSetCursor(ref Message m) {
            if (IsCursorOverLockedDivider) {
                m.Result = (IntPtr) 1;
                return false;
            }
            return true;
        }






        protected bool HandleMouseMove(ref Message m) {


            if (ListView.TriggerCellOverEventsWhenOverHeader) {
                int x = m.LParam.ToInt32() & 0xFFFF;
                int y = (m.LParam.ToInt32() >> 16) & 0xFFFF;
                ListView.HandleMouseMove(new Point(x, y));
            }

            int columnIndex = ColumnIndexUnderCursor;




            if (columnIndex != columnShowingTip && !ListView.IsDesignMode) {
                ToolTip.PopToolTip(this);
                columnShowingTip = columnIndex;
            }


            int checkBoxUnderCursor = GetColumnCheckBoxUnderCursor();
            if (checkBoxUnderCursor != lastCheckBoxUnderCursor) {
                Invalidate();
                lastCheckBoxUnderCursor = checkBoxUnderCursor;
            }

            return true;
        }

        private int columnShowingTip = -1;
        private int lastCheckBoxUnderCursor = -1;






        protected bool HandleMouseLeave(ref Message m) {

            if (ListView.TriggerCellOverEventsWhenOverHeader)
                ListView.HandleMouseMove(new Point(-1, -1));

            return true;
        }






        protected bool HandleNotify(ref Message m) {

            if (m.LParam == IntPtr.Zero)
                return false;

            NativeMethods.NMHDR nmhdr = (NativeMethods.NMHDR)m.GetLParam(typeof(NativeMethods.NMHDR));
            switch (nmhdr.code)
            {

                case ToolTipControl.TTN_SHOW:


                    return ToolTip.HandleShow(ref m);

                case ToolTipControl.TTN_POP:


                    return ToolTip.HandlePop(ref m);

                case ToolTipControl.TTN_GETDISPINFO:


                    return ToolTip.HandleGetDispInfo(ref m);
            }

            return false;
        }






        internal virtual bool HandleHeaderCustomDraw(ref Message m) {
            const int CDRF_NEWFONT = 2;
            const int CDRF_SKIPDEFAULT = 4;
            const int CDRF_NOTIFYPOSTPAINT = 0x10;
            const int CDRF_NOTIFYITEMDRAW = 0x20;

            const int CDDS_PREPAINT = 1;
            const int CDDS_POSTPAINT = 2;
            const int CDDS_ITEM = 0x00010000;
            const int CDDS_ITEMPREPAINT = (CDDS_ITEM | CDDS_PREPAINT);
            const int CDDS_ITEMPOSTPAINT = (CDDS_ITEM | CDDS_POSTPAINT);

            NativeMethods.NMCUSTOMDRAW nmcustomdraw = (NativeMethods.NMCUSTOMDRAW) m.GetLParam(typeof (NativeMethods.NMCUSTOMDRAW));

            switch (nmcustomdraw.dwDrawStage) {
                case CDDS_PREPAINT:
                    cachedNeedsCustomDraw = NeedsCustomDraw();
                    m.Result = (IntPtr) CDRF_NOTIFYITEMDRAW;
                    return true;

                case CDDS_ITEMPREPAINT:
                    int columnIndex = nmcustomdraw.dwItemSpec.ToInt32();
                    OLVColumn column = ListView.GetColumn(columnIndex);






                    if (cachedNeedsCustomDraw) {
                        using (Graphics g = Graphics.FromHdc(nmcustomdraw.hdc)) {
                            g.TextRenderingHint = ObjectListView.TextRenderingHint;
                            CustomDrawHeaderCell(g, columnIndex, nmcustomdraw.uItemState);
                        }
                        m.Result = (IntPtr) CDRF_SKIPDEFAULT;
                    } else {
                        const int CDIS_SELECTED = 1;
                        bool isPressed = ((nmcustomdraw.uItemState & CDIS_SELECTED) == CDIS_SELECTED);


                        bool isHot = columnIndex == ColumnIndexUnderCursor;

                        Font f = CalculateFont(column, isHot, isPressed);

                        fontHandle = f.ToHfont();
                        NativeMethods.SelectObject(nmcustomdraw.hdc, fontHandle);

                        m.Result = (IntPtr) (CDRF_NEWFONT | CDRF_NOTIFYPOSTPAINT);
                    }

                    return true;

                case CDDS_ITEMPOSTPAINT:
                    if (fontHandle != IntPtr.Zero) {
                        NativeMethods.DeleteObject(fontHandle);
                        fontHandle = IntPtr.Zero;
                    }
                    break;
            }

            return false;
        }

        private bool cachedNeedsCustomDraw;
        private IntPtr fontHandle;







        protected bool HandleLayout(ref Message m) {
            if (ListView.HeaderStyle == ColumnHeaderStyle.None)
                return true;

            NativeMethods.HDLAYOUT hdlayout = (NativeMethods.HDLAYOUT) m.GetLParam(typeof (NativeMethods.HDLAYOUT));
            NativeMethods.RECT rect = (NativeMethods.RECT) Marshal.PtrToStructure(hdlayout.prc, typeof (NativeMethods.RECT));
            NativeMethods.WINDOWPOS wpos = (NativeMethods.WINDOWPOS) Marshal.PtrToStructure(hdlayout.pwpos, typeof (NativeMethods.WINDOWPOS));

            using (Graphics g = ListView.CreateGraphics()) {
                g.TextRenderingHint = ObjectListView.TextRenderingHint;
                int height = CalculateHeight(g);
                wpos.hwnd = Handle;
                wpos.hwndInsertAfter = IntPtr.Zero;
                wpos.flags = NativeMethods.SWP_FRAMECHANGED;
                wpos.x = rect.left;
                wpos.y = rect.top;
                wpos.cx = rect.right - rect.left;
                wpos.cy = height;

                rect.top = height;

                Marshal.StructureToPtr(rect, hdlayout.prc, false);
                Marshal.StructureToPtr(wpos, hdlayout.pwpos, false);
            }

            ListView.BeginInvoke((MethodInvoker) delegate {
                Invalidate();
                ListView.Invalidate();
            });
            return false;
        }






        protected bool HandleDestroy(ref Message m) {
            if (toolTip != null) {
                toolTip.Showing -= new EventHandler<ToolTipShowingEventArgs>(ListView.HeaderToolTipShowingCallback);
            }
            return false;
        }

        #endregion

        #region Rendering






        protected bool NeedsCustomDraw() {
            if (WordWrap)
                return true;
            
            if (ListView.HeaderUsesThemes)
                return false;

            if (NeedsCustomDraw(ListView.HeaderFormatStyle))
                return true;
            
            foreach (OLVColumn column in ListView.Columns) {
                if (column.HasHeaderImage ||
                    !column.ShowTextInHeader ||
                    column.IsHeaderVertical || 
                    HasFilterIndicator(column) ||
                    HasCheckBox(column) ||
                    column.TextAlign != column.HeaderTextAlignOrDefault ||
                    (column.Index == 0 && column.HeaderTextAlignOrDefault != HorizontalAlignment.Left) ||
                    NeedsCustomDraw(column.HeaderFormatStyle))
                    return true;
            }

            return false;
        }

        private bool NeedsCustomDraw(HeaderFormatStyle style) {
            if (style == null)
                return false;

            return (NeedsCustomDraw(style.Normal) || 
                NeedsCustomDraw(style.Hot) ||
                NeedsCustomDraw(style.Pressed));
        }

        private bool NeedsCustomDraw(HeaderStateStyle style) {
            if (style == null)
                return false;



            if (!style.BackColor.IsEmpty)
                return true;
            
            if (style.FrameWidth > 0f && !style.FrameColor.IsEmpty)
                return true;

            return (!style.ForeColor.IsEmpty && style.ForeColor != Color.Black);
        }







        protected void CustomDrawHeaderCell(Graphics g, int columnIndex, int itemState) {
            OLVColumn column = ListView.GetColumn(columnIndex);

            bool hasCheckBox = HasCheckBox(column);
            bool isMouseOverCheckBox = columnIndex == lastCheckBoxUnderCursor;
            bool isMouseDownOnCheckBox = isMouseOverCheckBox && Control.MouseButtons == MouseButtons.Left;
            bool isHot = (columnIndex == ColumnIndexUnderCursor) && (!(hasCheckBox && isMouseOverCheckBox));

            const int CDIS_SELECTED = 1;
            bool isPressed = ((itemState & CDIS_SELECTED) == CDIS_SELECTED);




            HeaderStateStyle stateStyle = CalculateStateStyle(column, isHot, isPressed);


            Rectangle fullCellBounds = GetItemRect(columnIndex);
            if (column.HeaderDrawing != null)
            {
                if (!column.HeaderDrawing(g, fullCellBounds, columnIndex, column, isPressed, stateStyle))
                    return;
            }


            if (ListView.HeaderUsesThemes &&
                VisualStyleRenderer.IsSupported &&
                VisualStyleRenderer.IsElementDefined(VisualStyleElement.Header.Item.Normal))
                DrawThemedBackground(g, fullCellBounds, columnIndex, isPressed, isHot);
            else
                DrawUnthemedBackground(g, fullCellBounds, columnIndex, isPressed, isHot, stateStyle);
            
            Rectangle r = GetHeaderDrawRect(columnIndex);


            if (HasSortIndicator(column)) {
                if (ListView.HeaderUsesThemes &&
                    VisualStyleRenderer.IsSupported &&
                    VisualStyleRenderer.IsElementDefined(VisualStyleElement.Header.SortArrow.SortedUp))
                    DrawThemedSortIndicator(g, r);
                else
                    r = DrawUnthemedSortIndicator(g, r);
            }

            if (HasFilterIndicator(column))
                r = DrawFilterIndicator(g, r);

            if (hasCheckBox)
                r = DrawCheckBox(g, r, column.HeaderCheckState, column.HeaderCheckBoxDisabled, isMouseOverCheckBox, isMouseDownOnCheckBox);





            DrawHeaderImageAndText(g, r, column, stateStyle);
        }

        private Rectangle DrawCheckBox(Graphics g, Rectangle r, CheckState checkState, bool isDisabled, bool isHot,
            bool isPressed) {
            CheckBoxState checkBoxState = GetCheckBoxState(checkState, isDisabled, isHot, isPressed);
            Rectangle checkBoxBounds = CalculateCheckBoxBounds(g, r);
            CheckBoxRenderer.DrawCheckBox(g, checkBoxBounds.Location, checkBoxState);


            int newX = checkBoxBounds.Right + 3;
            r.Width -= (newX - r.X);
            r.X = newX;

            return r;
        }

        private Rectangle CalculateCheckBoxBounds(Graphics g, Rectangle cellBounds) {
            Size checkBoxSize = CheckBoxRenderer.GetGlyphSize(g, CheckBoxState.CheckedNormal);


            int topOffset = (cellBounds.Height - checkBoxSize.Height)/2;
            return new Rectangle(cellBounds.X + 3, cellBounds.Y + topOffset, checkBoxSize.Width, checkBoxSize.Height);
        }

        private CheckBoxState GetCheckBoxState(CheckState checkState, bool isDisabled, bool isHot, bool isPressed) {

            if (isDisabled) {
                switch (checkState) {
                    case CheckState.Checked:
                        return CheckBoxState.CheckedDisabled;
                    case CheckState.Unchecked:
                        return CheckBoxState.UncheckedDisabled;
                    default:
                        return CheckBoxState.MixedDisabled;
                }
            }


            if (isPressed) {
                switch (checkState) {
                    case CheckState.Checked:
                        return CheckBoxState.CheckedPressed;
                    case CheckState.Unchecked:
                        return CheckBoxState.UncheckedPressed;
                    default:
                        return CheckBoxState.MixedPressed;
                }
            }


            if (isHot) {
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










        protected void DrawUnthemedBackground(Graphics g, Rectangle r, int columnIndex, bool isPressed, bool isHot, HeaderStateStyle stateStyle) {
            if (stateStyle.BackColor.IsEmpty)


                if (VisualStyleRenderer.IsSupported &&
                    VisualStyleRenderer.IsElementDefined(VisualStyleElement.Header.Item.Normal))
                    DrawThemedBackground(g, r, columnIndex, isPressed, isHot);
                else
                    ControlPaint.DrawBorder3D(g, r, Border3DStyle.RaisedInner);
            else {
                using (Brush b = new SolidBrush(stateStyle.BackColor))
                    g.FillRectangle(b, r);
            }


            if (!stateStyle.FrameColor.IsEmpty && stateStyle.FrameWidth > 0f) {
                RectangleF r2 = r;
                r2.Inflate(-stateStyle.FrameWidth, -stateStyle.FrameWidth);
                using (Pen pen = new Pen(stateStyle.FrameColor, stateStyle.FrameWidth))
                    g.DrawRectangle(pen, r2.X, r2.Y, r2.Width, r2.Height);
            }
        }









        protected void DrawThemedBackground(Graphics g, Rectangle r, int columnIndex, bool isPressed, bool isHot) {
            int part = 1;
            if (columnIndex == 0 &&
                VisualStyleRenderer.IsElementDefined(VisualStyleElement.Header.ItemLeft.Normal))
                part = 2;
            if (columnIndex == ListView.Columns.Count - 1 &&
                VisualStyleRenderer.IsElementDefined(VisualStyleElement.Header.ItemRight.Normal))
                part = 3;

            int state = 1;
            if (isPressed)
                state = 3;
            else if (isHot)
                state = 2;

            VisualStyleRenderer renderer = new VisualStyleRenderer("HEADER", part, state);
            renderer.DrawBackground(g, r);
        }






        protected void DrawThemedSortIndicator(Graphics g, Rectangle r) {
            VisualStyleRenderer renderer2 = null;
            if (ListView.LastSortOrder == SortOrder.Ascending)
                renderer2 = new VisualStyleRenderer(VisualStyleElement.Header.SortArrow.SortedUp);
            if (ListView.LastSortOrder == SortOrder.Descending)
                renderer2 = new VisualStyleRenderer(VisualStyleElement.Header.SortArrow.SortedDown);
            if (renderer2 != null) {
                Size sz = renderer2.GetPartSize(g, ThemeSizeType.True);
                Point pt = renderer2.GetPoint(PointProperty.Offset);

                if (pt.X == 0 && pt.Y == 0)
                    pt = new Point(r.X + (r.Width/2) - (sz.Width/2), r.Y);
                renderer2.DrawBackground(g, new Rectangle(pt, sz));
            }
        }







        protected Rectangle DrawUnthemedSortIndicator(Graphics g, Rectangle r) {


            const int triangleHeight = 16;
            const int triangleWidth = 16;
            const int midX = triangleWidth/2;
            const int midY = (triangleHeight/2) - 1;
            const int deltaX = midX - 2;
            const int deltaY = deltaX/2;

            Point triangleLocation = new Point(r.Right - triangleWidth - 2, r.Top + (r.Height - triangleHeight)/2);
            Point[] pts = new Point[] {triangleLocation, triangleLocation, triangleLocation};

            if (ListView.LastSortOrder == SortOrder.Ascending) {
                pts[0].Offset(midX - deltaX, midY + deltaY);
                pts[1].Offset(midX, midY - deltaY - 1);
                pts[2].Offset(midX + deltaX, midY + deltaY);
            } else {
                pts[0].Offset(midX - deltaX, midY - deltaY);
                pts[1].Offset(midX, midY + deltaY);
                pts[2].Offset(midX + deltaX, midY - deltaY);
            }

            g.FillPolygon(Brushes.SlateGray, pts);
            r.Width -= triangleWidth;
            return r;
        }







        protected Rectangle DrawFilterIndicator(Graphics g, Rectangle r) {
            int width = CalculateFilterIndicatorWidth(r);
            if (width <= 0)
                return r;

            Image indicator = Resources.ColumnFilterIndicator;
            int x = r.Right - width;
            int y = r.Top + (r.Height - indicator.Height)/2;
            g.DrawImageUnscaled(indicator, x, y);

            r.Width -= width;
            return r;
        }

        private int CalculateFilterIndicatorWidth(Rectangle r) {
            if (Resources.ColumnFilterIndicator == null || r.Width < 48)
                return 0;
            return Resources.ColumnFilterIndicator.Width + 1;
        }








        protected void DrawHeaderImageAndText(Graphics g, Rectangle r, OLVColumn column, HeaderStateStyle stateStyle) {

            TextFormatFlags flags = TextFormatFlags;
            flags |= TextFormatFlags.VerticalCenter;
            if (column.HeaderTextAlignOrDefault == HorizontalAlignment.Center)
                flags |= TextFormatFlags.HorizontalCenter;
            if (column.HeaderTextAlignOrDefault == HorizontalAlignment.Right)
                flags |= TextFormatFlags.Right;

            Font f = ListView.HeaderUsesThemes ? ListView.Font : stateStyle.Font ?? ListView.Font;
            Color color = ListView.HeaderUsesThemes ? Color.Black : stateStyle.ForeColor;
            if (color.IsEmpty)
                color = Color.Black;

            const int imageTextGap = 3;

            if (column.IsHeaderVertical) {
                DrawVerticalText(g, r, column, f, color);
            } else {

                if (column.HasHeaderImage && r.Width > column.ImageList.ImageSize.Width*2)
                    DrawImageAndText(g, r, column, flags, f, color, imageTextGap);
                else
                    DrawText(g, r, column, flags, f, color);
            }
        }

        private void DrawText(Graphics g, Rectangle r, OLVColumn column, TextFormatFlags flags, Font f, Color color) {
            if (column.ShowTextInHeader)
                TextRenderer.DrawText(g, column.Text, f, r, color, Color.Transparent, flags);
        }

        private void DrawImageAndText(Graphics g, Rectangle r, OLVColumn column, TextFormatFlags flags, Font f,
            Color color, int imageTextGap) {
            Rectangle textRect = r;
            textRect.X += (column.ImageList.ImageSize.Width + imageTextGap);
            textRect.Width -= (column.ImageList.ImageSize.Width + imageTextGap);

            Size textSize = Size.Empty;
            if (column.ShowTextInHeader)
                textSize = TextRenderer.MeasureText(g, column.Text, f, textRect.Size, flags);

            int imageY = r.Top + ((r.Height - column.ImageList.ImageSize.Height)/2);
            int imageX = textRect.Left;
            if (column.HeaderTextAlignOrDefault == HorizontalAlignment.Center)
                imageX = textRect.Left + ((textRect.Width - textSize.Width)/2);
            if (column.HeaderTextAlignOrDefault == HorizontalAlignment.Right)
                imageX = textRect.Right - textSize.Width;
            imageX -= (column.ImageList.ImageSize.Width + imageTextGap);

            column.ImageList.Draw(g, imageX, imageY, column.ImageList.Images.IndexOfKey(column.HeaderImageKey));

            DrawText(g, textRect, column, flags, f, color);
        }

        private static void DrawVerticalText(Graphics g, Rectangle r, OLVColumn column, Font f, Color color) {
            try {




                Matrix m = new Matrix();
                m.RotateAt(-90, new Point(r.X, r.Bottom));
                m.Translate(0, r.Height);
                g.Transform = m;
                StringFormat fmt = new StringFormat(StringFormatFlags.NoWrap);
                fmt.Alignment = StringAlignment.Near;
                fmt.LineAlignment = column.HeaderTextAlignAsStringAlignment;



                Rectangle textRect = r;
                textRect.Width = r.Height;
                textRect.Height = r.Width;
                using (Brush b = new SolidBrush(color))
                    g.DrawString(column.Text, f, b, textRect, fmt);
            }
            finally {
                g.ResetTransform();
            }
        }






        protected HeaderFormatStyle CalculateHeaderStyle(OLVColumn column) {
            return column.HeaderFormatStyle ?? ListView.HeaderFormatStyle ?? new HeaderFormatStyle();
        }








        protected HeaderStateStyle CalculateStateStyle(OLVColumn column, bool isHot, bool isPressed) {
            HeaderFormatStyle headerStyle = CalculateHeaderStyle(column);
            if (ListView.IsDesignMode) 
                return headerStyle.Normal;
            if (isPressed)
                return headerStyle.Pressed;
            if (isHot)
                return headerStyle.Hot;
            return headerStyle.Normal;
        }








        protected Font CalculateFont(OLVColumn column, bool isHot, bool isPressed) {
            HeaderStateStyle stateStyle = CalculateStateStyle(column, isHot, isPressed);
            return stateStyle.Font ?? ListView.Font;
        }




        protected TextFormatFlags TextFormatFlags {
            get {
                TextFormatFlags flags = TextFormatFlags.EndEllipsis | 
                    TextFormatFlags.NoPrefix |
                    TextFormatFlags.WordEllipsis | 
                    TextFormatFlags.PreserveGraphicsTranslateTransform;
                if (WordWrap)
                    flags |= TextFormatFlags.WordBreak;
                else
                    flags |= TextFormatFlags.SingleLine;
                if (ListView.RightToLeft == RightToLeft.Yes)
                    flags |= TextFormatFlags.RightToLeft;

                return flags;
            }
        }







        internal OlvListViewHitTestInfo.HeaderHitTestInfo HitTest(int x, int y)
        {
            Rectangle r = ClientRectangle;
            if (!r.Contains(x, y))
                return null;

            Point pt = new Point(x + ListView.LowLevelScrollPosition.X, y);

            OlvListViewHitTestInfo.HeaderHitTestInfo hti = new OlvListViewHitTestInfo.HeaderHitTestInfo();
            hti.ColumnIndex = NativeMethods.GetColumnUnderPoint(Handle, pt);
            hti.IsOverCheckBox = IsPointOverHeaderCheckBox(hti.ColumnIndex, pt);
            hti.OverDividerIndex = NativeMethods.GetDividerUnderPoint(Handle, pt);

            return hti;
        }

        #endregion
    }
}
