/*
 * DropSink.cs - Add drop sink ability to an ObjectListView
 *
 * Author: Phillip Piper
 * Date: 2009-03-17 5:15 PM
 *
 * Change log:
 * v2.9
 * 2015-07-08   JPP  - Added SimpleDropSink.EnableFeedback to allow all the pretty and helpful
 *                     user feedback during drags to be turned off
 * v2.7
 * 2011-04-20   JPP  - Rewrote how ModelDropEventArgs.RefreshObjects() works on TreeListViews
 * v2.4.1
 * 2010-08-24   JPP  - Moved AcceptExternal property up to SimpleDragSource.
 * v2.3
 * 2009-09-01   JPP  - Correctly handle case where RefreshObjects() is called for
 *                     objects that were children but are now roots.
 * 2009-08-27   JPP  - Added ModelDropEventArgs.RefreshObjects() to simplify updating after
 *                     a drag-drop operation
 * 2009-08-19   JPP  - Changed to use OlvHitTest()
 * v2.2.1
 * 2007-07-06   JPP  - Added StandardDropActionFromKeys property to OlvDropEventArgs
 * v2.2
 * 2009-05-17   JPP  - Added a Handled flag to OlvDropEventArgs
 *                   - Tweaked the appearance of the drop-on-background feedback
 * 2009-04-15   JPP  - Separated DragDrop.cs into DropSink.cs
 * 2009-03-17   JPP  - Initial version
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
using System.Collections;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace BrightIdeasSoftware
{




    public interface IDropSink
    {



        ObjectListView ListView { get; set; }











        void DrawFeedback(Graphics g, Rectangle bounds);









        void Drop(DragEventArgs args);






        void Enter(DragEventArgs args);





        void GiveFeedback(GiveFeedbackEventArgs args);




        void Leave();








        void Over(DragEventArgs args);





        void QueryContinue(QueryContinueDragEventArgs args);
    }





    public class AbstractDropSink : IDropSink
    {
        #region IDropSink Members




        public virtual ObjectListView ListView {
            get { return listView; }
            set { listView = value; }
        }
        private ObjectListView listView;











        public virtual void DrawFeedback(Graphics g, Rectangle bounds) {
        }









        public virtual void Drop(DragEventArgs args) {
            Cleanup();
        }






        public virtual void Enter(DragEventArgs args) {
        }




        public virtual void Leave() {
            Cleanup();
        }








        public virtual void Over(DragEventArgs args) {
        }







        public virtual void GiveFeedback(GiveFeedbackEventArgs args) {
            args.UseDefaultCursors = true;
        }











        public virtual void QueryContinue(QueryContinueDragEventArgs args) {
        }


        #endregion

        #region Commands





        protected virtual void Cleanup() {
        }

        #endregion
    }




    [Flags]
    public enum DropTargetLocation
    {



        None = 0,




        Background = 0x01,




        Item = 0x02,






        BetweenItems = 0x04,




        AboveItem = 0x08,




        BelowItem = 0x10,




        SubItem = 0x20,




        RightOfItem = 0x40,




        LeftOfItem = 0x80
    }







    public class SimpleDropSink : AbstractDropSink
    {
        #region Life and death




        public SimpleDropSink() {
            timer = new Timer();
            timer.Interval = 250;
            timer.Tick += new EventHandler(timer_Tick);

            CanDropOnItem = true;




            FeedbackColor = Color.FromArgb(180, Color.MediumBlue);
            billboard = new BillboardOverlay();
        }

        #endregion

        #region Public properties




        public DropTargetLocation AcceptableLocations {
            get { return acceptableLocations; }
            set { acceptableLocations = value; }
        }
        private DropTargetLocation acceptableLocations;
        



        public bool AcceptExternal {
            get { return acceptExternal; }
            set { acceptExternal = value; }
        }
        private bool acceptExternal = true;






        public bool AutoScroll {
            get { return autoScroll; }
            set { autoScroll = value; }
        }
        private bool autoScroll = true;






        public BillboardOverlay Billboard {
            get { return billboard; }
            set { billboard = value; }
        }
        private BillboardOverlay billboard;




        public bool CanDropBetween {
            get { return (AcceptableLocations & DropTargetLocation.BetweenItems) == DropTargetLocation.BetweenItems; }
            set {
                if (value)
                    AcceptableLocations |= DropTargetLocation.BetweenItems;
                else 
                    AcceptableLocations &= ~DropTargetLocation.BetweenItems;
            }
        }




        public bool CanDropOnBackground {
            get { return (AcceptableLocations & DropTargetLocation.Background) == DropTargetLocation.Background; }
            set {
                if (value)
                    AcceptableLocations |= DropTargetLocation.Background;
                else
                    AcceptableLocations &= ~DropTargetLocation.Background;
            }
        }




        public bool CanDropOnItem {
            get { return (AcceptableLocations & DropTargetLocation.Item) == DropTargetLocation.Item; }
            set {
                if (value)
                    AcceptableLocations |= DropTargetLocation.Item;
                else
                    AcceptableLocations &= ~DropTargetLocation.Item;
            }
        }




        public bool CanDropOnSubItem {
            get { return (AcceptableLocations & DropTargetLocation.SubItem) == DropTargetLocation.SubItem; }
            set {
                if (value)
                    AcceptableLocations |= DropTargetLocation.SubItem;
                else
                    AcceptableLocations &= ~DropTargetLocation.SubItem;
            }
        }







        public bool EnableFeedback {
            get { return enableFeedback; }
            set { enableFeedback = value; }
        }
        private bool enableFeedback = true;




        public int DropTargetIndex {
            get { return dropTargetIndex; }
            set {
                if (dropTargetIndex != value) {
                    dropTargetIndex = value;
                    ListView.Invalidate();
                }
            }
        }
        private int dropTargetIndex = -1;




        public OLVListItem DropTargetItem {
            get {
                return ListView.GetItem(DropTargetIndex);
            }
        }




        public DropTargetLocation DropTargetLocation {
            get { return dropTargetLocation; }
            set {
                if (dropTargetLocation != value) {
                    dropTargetLocation = value;
                    ListView.Invalidate();
                }
            }
        }
        private DropTargetLocation dropTargetLocation;




        public int DropTargetSubItemIndex {
            get { return dropTargetSubItemIndex; }
            set {
                if (dropTargetSubItemIndex != value) {
                    dropTargetSubItemIndex = value;
                    ListView.Invalidate();
                }
            }
        }
        private int dropTargetSubItemIndex = -1;




        public Color FeedbackColor {
            get { return feedbackColor; }
            set { feedbackColor = value; }
        }
        private Color feedbackColor;




        public bool IsAltDown {
            get { return (KeyState & 32) == 32; }
        }




        public bool IsAnyModifierDown {
            get { return (KeyState & (4 + 8 + 32)) != 0; }
        }




        public bool IsControlDown {
            get { return (KeyState & 8) == 8; }
        }




        public bool IsLeftMouseButtonDown {
            get { return (KeyState & 1) == 1; }
        }




        public bool IsMiddleMouseButtonDown {
            get { return (KeyState & 16) == 16; }
        }




        public bool IsRightMouseButtonDown {
            get { return (KeyState & 2) == 2; }
        }




        public bool IsShiftDown {
            get { return (KeyState & 4) == 4; }
        }




        public int KeyState {
            get { return keyState; }
            set { keyState = value; }
        }
        private int keyState;






        public bool UseDefaultCursors {
            get { return useDefaultCursors; }
            set { useDefaultCursors = value; }
        }
        private bool useDefaultCursors = true;

        #endregion

        #region Events









        public event EventHandler<OlvDropEventArgs> CanDrop;




        public event EventHandler<OlvDropEventArgs> Dropped;










        public event EventHandler<ModelDropEventArgs> ModelCanDrop;





        public event EventHandler<ModelDropEventArgs> ModelDropped;

        #endregion

        #region DropSink Interface





        protected override void Cleanup() {
            DropTargetLocation = DropTargetLocation.None;
            ListView.FullRowSelect = originalFullRowSelect;
            Billboard.Text = null;
        }











        public override void DrawFeedback(Graphics g, Rectangle bounds) {
            g.SmoothingMode = ObjectListView.SmoothingMode;

            if (EnableFeedback) {
                switch (DropTargetLocation) {
                    case DropTargetLocation.Background:
                        DrawFeedbackBackgroundTarget(g, bounds);
                        break;
                    case DropTargetLocation.Item:
                        DrawFeedbackItemTarget(g, bounds);
                        break;
                    case DropTargetLocation.AboveItem:
                        DrawFeedbackAboveItemTarget(g, bounds);
                        break;
                    case DropTargetLocation.BelowItem:
                        DrawFeedbackBelowItemTarget(g, bounds);
                        break;
                }
            }

            if (Billboard != null) {
                Billboard.Draw(ListView, g, bounds);
            }
        }





        public override void Drop(DragEventArgs args) {
            dropEventArgs.DragEventArgs = args;
            TriggerDroppedEvent(args);
            timer.Stop();
            Cleanup();
        }






        public override void Enter(DragEventArgs args) {












            originalFullRowSelect = ListView.FullRowSelect;
            ListView.FullRowSelect = false;


            dropEventArgs = new ModelDropEventArgs();
            dropEventArgs.DropSink = this;
            dropEventArgs.ListView = ListView;
            dropEventArgs.DragEventArgs = args;
            dropEventArgs.DataObject = args.Data;
            if (args.Data is OLVDataObject olvData) {
                dropEventArgs.SourceListView = olvData.ListView;
                dropEventArgs.SourceModels = olvData.ModelObjects;
            }

            Over(args);
        }





        public override void GiveFeedback(GiveFeedbackEventArgs args) {
            args.UseDefaultCursors = UseDefaultCursors;
        }





        public override void Over(DragEventArgs args) {

            dropEventArgs.DragEventArgs = args;
            KeyState = args.KeyState;
            Point pt = ListView.PointToClient(new Point(args.X, args.Y));
            args.Effect = CalculateDropAction(args, pt);
            CheckScrolling(pt);
        }

        #endregion
        
        #region Events





        protected virtual void TriggerDroppedEvent(DragEventArgs args) {
            dropEventArgs.Handled = false;


            if (dropEventArgs.SourceListView != null) 
                OnModelDropped(dropEventArgs);

            if (!dropEventArgs.Handled)
                OnDropped(dropEventArgs);
        }





        protected virtual void OnCanDrop(OlvDropEventArgs args) {
            if (CanDrop != null)
                CanDrop(this, args);
        }





        protected virtual void OnDropped(OlvDropEventArgs args) {
            if (Dropped != null)
                Dropped(this, args);
        }





        protected virtual void OnModelCanDrop(ModelDropEventArgs args) {


            if (!AcceptExternal && args.SourceListView != null && args.SourceListView != ListView) {
                args.Effect = DragDropEffects.None;
                args.DropTargetLocation = DropTargetLocation.None;
                args.InfoMessage = "This list doesn't accept drops from other lists";
                return;
            }

            if (ModelCanDrop != null)
                ModelCanDrop(this, args);
        }





        protected virtual void OnModelDropped(ModelDropEventArgs args) {
            if (ModelDropped != null)
                ModelDropped(this, args);
        }

        #endregion

        #region Implementation

        private void timer_Tick(object sender, EventArgs e) {
            HandleTimerTick();
        }





        protected virtual void HandleTimerTick() {




            if ((IsLeftMouseButtonDown && (Control.MouseButtons & MouseButtons.Left) != MouseButtons.Left) ||
                (IsMiddleMouseButtonDown && (Control.MouseButtons & MouseButtons.Middle) != MouseButtons.Middle) ||
                (IsRightMouseButtonDown && (Control.MouseButtons & MouseButtons.Right) != MouseButtons.Right)) {
                timer.Stop();
                Cleanup();
                return;
            }


            const int GRACE_PERIMETER = 30;

            Point pt = ListView.PointToClient(Cursor.Position);
            Rectangle r2 = ListView.ClientRectangle;
            r2.Inflate(GRACE_PERIMETER, GRACE_PERIMETER);
            if (r2.Contains(pt)) {
                ListView.LowLevelScroll(0, scrollAmount);
            }
        }







        protected virtual void CalculateDropTarget(OlvDropEventArgs args, Point pt) {
            const int SMALL_VALUE = 3;
            DropTargetLocation location = DropTargetLocation.None;
            int targetIndex = -1;
            int targetSubIndex = 0;

            if (CanDropOnBackground)
                location = DropTargetLocation.Background;




            OlvListViewHitTestInfo info = ListView.OlvHitTest(pt.X, pt.Y);
            if (info.Item != null && CanDropOnItem) {
                location = DropTargetLocation.Item;
                targetIndex = info.Item.Index;
                if (info.SubItem != null && CanDropOnSubItem)
                    targetSubIndex = info.Item.SubItems.IndexOf(info.SubItem);
            }



            if (CanDropBetween && ListView.GetItemCount() > 0) {


                if (location == DropTargetLocation.Item) {
                    if (pt.Y - SMALL_VALUE <= info.Item.Bounds.Top)
                        location = DropTargetLocation.AboveItem;
                    if (pt.Y + SMALL_VALUE >= info.Item.Bounds.Bottom)
                        location = DropTargetLocation.BelowItem;
                } else {


                    info = ListView.OlvHitTest(pt.X, pt.Y + SMALL_VALUE);
                    if (info.Item != null) {
                        targetIndex = info.Item.Index;
                        location = DropTargetLocation.AboveItem;
                    } else {

                        info = ListView.OlvHitTest(pt.X, pt.Y - SMALL_VALUE);
                        if (info.Item != null) {
                            targetIndex = info.Item.Index;
                            location = DropTargetLocation.BelowItem;
                        }
                    }
                }
            }

            args.DropTargetLocation = location;
            args.DropTargetIndex = targetIndex;
            args.DropTargetSubItemIndex = targetSubIndex;
        }









        public virtual DragDropEffects CalculateDropAction(DragEventArgs args, Point pt) {

            CalculateDropTarget(dropEventArgs, pt);

            dropEventArgs.MouseLocation = pt;
            dropEventArgs.InfoMessage = null;
            dropEventArgs.Handled = false;

            if (dropEventArgs.SourceListView != null) {
                dropEventArgs.TargetModel = ListView.GetModelObject(dropEventArgs.DropTargetIndex);
                OnModelCanDrop(dropEventArgs);
            }

            if (!dropEventArgs.Handled)
                OnCanDrop(dropEventArgs);

            UpdateAfterCanDropEvent(dropEventArgs);

            return dropEventArgs.Effect;
        }






        public DragDropEffects CalculateStandardDropActionFromKeys() {
            if (IsControlDown) {
                if (IsShiftDown)
                    return DragDropEffects.Link;
                else
                    return DragDropEffects.Copy;
            } else {
                return DragDropEffects.Move;
            }
        }





        protected virtual void CheckScrolling(Point pt) {
            if (!AutoScroll)
                return;

            Rectangle r = ListView.ContentRectangle;
            int rowHeight = ListView.RowHeightEffective;
            int close = rowHeight;


            if (ListView.View == View.Tile)
                close /= 2;

            if (pt.Y <= (r.Top + close)) {

                timer.Interval = ((pt.Y <= (r.Top + close / 2)) ? 100 : 350);
                timer.Start();
                scrollAmount = -rowHeight;
            } else {
                if (pt.Y >= (r.Bottom - close)) {
                    timer.Interval = ((pt.Y >= (r.Bottom - close / 2)) ? 100 : 350);
                    timer.Start();
                    scrollAmount = rowHeight;
                } else {
                    timer.Stop();
                }
            }
        }






        protected virtual void UpdateAfterCanDropEvent(OlvDropEventArgs args) {
            DropTargetIndex = args.DropTargetIndex;
            DropTargetLocation = args.DropTargetLocation;
            DropTargetSubItemIndex = args.DropTargetSubItemIndex;

            if (Billboard != null) {
                Point pt = args.MouseLocation;
                pt.Offset(5, 5);
                if (Billboard.Text != dropEventArgs.InfoMessage || Billboard.Location != pt) {
                    Billboard.Text = dropEventArgs.InfoMessage;
                    Billboard.Location = pt;
                    ListView.Invalidate();
                }
            }
        }

        #endregion

        #region Rendering






        protected virtual void DrawFeedbackBackgroundTarget(Graphics g, Rectangle bounds) {
            float penWidth = 12.0f;
            Rectangle r = bounds;
            r.Inflate((int)-penWidth / 2, (int)-penWidth / 2);
            using (Pen p = new Pen(Color.FromArgb(128, FeedbackColor), penWidth)) {
                using (GraphicsPath path = GetRoundedRect(r, 30.0f)) {
                    g.DrawPath(p, path);
                }
            }
        }









        protected virtual void DrawFeedbackItemTarget(Graphics g, Rectangle bounds) {
            if (DropTargetItem == null)
                return;
            Rectangle r = CalculateDropTargetRectangle(DropTargetItem, DropTargetSubItemIndex);
            r.Inflate(1, 1);
            float diameter = r.Height / 3;
            using (GraphicsPath path = GetRoundedRect(r, diameter)) {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(48, FeedbackColor))) {
                    g.FillPath(b, path);
                }
                using (Pen p = new Pen(FeedbackColor, 3.0f)) {
                    g.DrawPath(p, path);
                }
            }
        }






        protected virtual void DrawFeedbackAboveItemTarget(Graphics g, Rectangle bounds) {
            if (DropTargetItem == null)
                return;

            Rectangle r = CalculateDropTargetRectangle(DropTargetItem, DropTargetSubItemIndex);
            DrawBetweenLine(g, r.Left, r.Top, r.Right, r.Top);
        }






        protected virtual void DrawFeedbackBelowItemTarget(Graphics g, Rectangle bounds) {
            if (DropTargetItem == null)
                return;

            Rectangle r = CalculateDropTargetRectangle(DropTargetItem, DropTargetSubItemIndex);
            DrawBetweenLine(g, r.Left, r.Bottom, r.Right, r.Bottom);
        }







        protected GraphicsPath GetRoundedRect(Rectangle rect, float diameter) {
            GraphicsPath path = new GraphicsPath();

            RectangleF arc = new RectangleF(rect.X, rect.Y, diameter, diameter);
            path.AddArc(arc, 180, 90);
            arc.X = rect.Right - diameter;
            path.AddArc(arc, 270, 90);
            arc.Y = rect.Bottom - diameter;
            path.AddArc(arc, 0, 90);
            arc.X = rect.Left;
            path.AddArc(arc, 90, 90);
            path.CloseFigure();

            return path;
        }








        protected virtual Rectangle CalculateDropTargetRectangle(OLVListItem item, int subItem) {
            if (subItem > 0)
                return item.SubItems[subItem].Bounds;
            
            Rectangle r = ListView.CalculateCellTextBounds(item, subItem);


            if (item.IndentCount > 0) {
                int indentWidth = ListView.SmallImageSize.Width;
                r.X += (indentWidth * item.IndentCount);
                r.Width -= (indentWidth * item.IndentCount);
            }

            return r;
        }









        protected virtual void DrawBetweenLine(Graphics g, int x1, int y1, int x2, int y2) {
            using (Brush b = new SolidBrush(FeedbackColor)) {
                int x = x1;
                int y = y1;
                using (GraphicsPath gp = new GraphicsPath()) {
                    gp.AddLine(
                        x, y + 5,
                        x, y - 5);
                    gp.AddBezier(
                        x, y - 6,
                        x + 3, y - 2,
                        x + 6, y - 1,
                        x + 11, y);
                    gp.AddBezier(
                        x + 11, y,
                        x + 6, y + 1,
                        x + 3, y + 2,
                        x, y + 6);
                    gp.CloseFigure();
                    g.FillPath(b, gp);
                }
                x = x2;
                y = y2;
                using (GraphicsPath gp = new GraphicsPath()) {
                    gp.AddLine(
                        x, y + 6,
                        x, y - 6);
                    gp.AddBezier(
                        x, y - 7,
                        x - 3, y - 2,
                        x - 6, y - 1,
                        x - 11, y);
                    gp.AddBezier(
                        x - 11, y,
                        x - 6, y + 1,
                        x - 3, y + 2,
                        x, y + 7);
                    gp.CloseFigure();
                    g.FillPath(b, gp);
                }
            }
            using (Pen p = new Pen(FeedbackColor, 3.0f)) {
                g.DrawLine(p, x1, y1, x2, y2);
            }
        }

        #endregion

        private Timer timer;
        private int scrollAmount;
        private bool originalFullRowSelect;
        private ModelDropEventArgs dropEventArgs;
    }

























    public class RearrangingDropSink : SimpleDropSink
    {



        public RearrangingDropSink() {
            CanDropBetween = true;
            CanDropOnBackground = true;
            CanDropOnItem = false;
        }





        public RearrangingDropSink(bool acceptDropsFromOtherLists)
            : this() {
            AcceptExternal = acceptDropsFromOtherLists;
        }





        protected override void OnModelCanDrop(ModelDropEventArgs args) {
            base.OnModelCanDrop(args);

            if (args.Handled)
                return;

            args.Effect = DragDropEffects.Move;


            if (!AcceptExternal && args.SourceListView != ListView) {
                args.Effect = DragDropEffects.None;
                args.DropTargetLocation = DropTargetLocation.None;
                args.InfoMessage = "This list doesn't accept drops from other lists";
            }


            if (args.DropTargetLocation == DropTargetLocation.Background && args.SourceListView == ListView) {
                args.Effect = DragDropEffects.None;
                args.DropTargetLocation = DropTargetLocation.None;
            }
        }





        protected override void OnModelDropped(ModelDropEventArgs args) {
            base.OnModelDropped(args);

            if (!args.Handled)
                RearrangeModels(args);
        }





        public virtual void RearrangeModels(ModelDropEventArgs args) {
            switch (args.DropTargetLocation) {
                case DropTargetLocation.AboveItem:
                    ListView.MoveObjects(args.DropTargetIndex, args.SourceModels);
                    break;
                case DropTargetLocation.BelowItem:
                    ListView.MoveObjects(args.DropTargetIndex + 1, args.SourceModels);
                    break;
                case DropTargetLocation.Background:
                    ListView.AddObjects(args.SourceModels);
                    break;
                default:
                    return;
            }

            if (args.SourceListView != ListView) {
                args.SourceListView.RemoveObjects(args.SourceModels);
            }
        }
    }





    public class OlvDropEventArgs : EventArgs
    {



        public OlvDropEventArgs() {
        }

        #region Data Properties




        public DragEventArgs DragEventArgs
        {
            get { return dragEventArgs; }
            internal set { dragEventArgs = value; }
        }
        private DragEventArgs dragEventArgs;




        public object DataObject
        {
            get { return dataObject; }
            internal set { dataObject = value; }
        }
        private object dataObject;




        public SimpleDropSink DropSink {
            get { return dropSink; }
            internal set { dropSink = value; }
        }
        private SimpleDropSink dropSink;




        public int DropTargetIndex {
            get { return dropTargetIndex; }
            set { dropTargetIndex = value; }
        }
        private int dropTargetIndex = -1;




        public DropTargetLocation DropTargetLocation {
            get { return dropTargetLocation; }
            set { dropTargetLocation = value; }
        }
        private DropTargetLocation dropTargetLocation;




        public int DropTargetSubItemIndex {
            get { return dropTargetSubItemIndex; }
            set { dropTargetSubItemIndex = value; }
        }
        private int dropTargetSubItemIndex = -1;




        public OLVListItem DropTargetItem {
            get {
                return ListView.GetItem(DropTargetIndex);
            }
            set {
                if (value == null)
                    DropTargetIndex = -1;
                else
                    DropTargetIndex = value.Index;
            }
        }




        public DragDropEffects Effect {
            get { return effect; }
            set { effect = value; }
        }
        private DragDropEffects effect;




        public bool Handled {
            get { return handled; }
            set { handled = value; }
        }
        private bool handled;








        public string InfoMessage {
            get { return infoMessage; }
            set { infoMessage = value; }
        }
        private string infoMessage;




        public ObjectListView ListView {
            get { return listView; }
            internal set { listView = value; }
        }
        private ObjectListView listView;




        public Point MouseLocation {
            get { return mouseLocation; }
            internal set { mouseLocation = value; }
        }
        private Point mouseLocation;




        public DragDropEffects StandardDropActionFromKeys {
            get {
                return DropSink.CalculateStandardDropActionFromKeys();
            }
        }

        #endregion
    }




    public class ModelDropEventArgs : OlvDropEventArgs
    {



        public ModelDropEventArgs()
        {
        }




        public IList SourceModels {
            get { return dragModels; }
            internal set { 
                dragModels = value;
                if (SourceListView is TreeListView tlv) {
                    foreach (object model in SourceModels) {
                        object parent = tlv.GetParent(model);
                        if (!toBeRefreshed.Contains(parent))
                            toBeRefreshed.Add(parent);
                    }
                }
            }
        }
        private IList dragModels;
        private ArrayList toBeRefreshed = new();




        public ObjectListView SourceListView {
            get { return sourceListView; }
            internal set { sourceListView = value; }
        }
        private ObjectListView sourceListView;





        public object TargetModel {
            get { return targetModel; }
            internal set { targetModel = value; }
        }
        private object targetModel;




        public void RefreshObjects() {

            toBeRefreshed.AddRange(SourceModels);
            if (SourceListView is not TreeListView tlv)
                SourceListView.RefreshObjects(toBeRefreshed);
            else
                tlv.RebuildAll(true);

            if (ListView is not TreeListView tlv2)
                ListView.RefreshObject(TargetModel);
            else
                tlv2.RebuildAll(true);
        }
    }
}
