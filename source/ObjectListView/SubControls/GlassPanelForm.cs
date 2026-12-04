/*
 * GlassPanelForm - A transparent form that is placed over an ObjectListView
 * to allow flicker-free overlay images during scrolling.
 *
 * Author: Phillip Piper
 * Date: 14/04/2009 4:36 PM
 *
 * Change log:
 * 2010-08-18   JPP  - Added WS_EX_TOOLWINDOW style so that the form won't appear in Alt-Tab list.
 * v2.4
 * 2010-03-11   JPP  - Work correctly in MDI applications -- more or less. Actually, less than more.
 *                     They don't crash but they don't correctly handle overlapping MDI children.
 *                     Overlays from one control are shown on top of other other windows.
 * 2010-03-09   JPP  - Correctly Unbind() when the related ObjectListView is disposed.
 * 2009-10-28   JPP  - Use FindForm() rather than TopMostControl, since the latter doesn't work
 *                     as I expected when the OLV is part of an MDI child window. Thanks to
 *                     wvd_vegt who tracked this down.
 * v2.3
 * 2009-08-19   JPP  - Only hide the glass pane on resize, not on move
 *                   - Each glass panel now only draws one overlays
 * v2.2
 * 2009-06-05   JPP  - Handle when owning window is a topmost window
 * 2009-04-14   JPP  - Initial version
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

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace BrightIdeasSoftware
{



    internal partial class GlassPanelForm : Form
    {
        public GlassPanelForm() {
            Name = "GlassPanelForm";
            Text = "GlassPanelForm";

            ClientSize = new Size(0, 0);
            ControlBox = false;
            FormBorderStyle = FormBorderStyle.None;
            SizeGripStyle = SizeGripStyle.Hide;
            StartPosition = FormStartPosition.Manual;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowIcon = false;
            ShowInTaskbar = false;
            FormBorderStyle = FormBorderStyle.None;

            SetStyle(ControlStyles.Selectable, false);
            
            Opacity = 0.5f;
            BackColor = Color.FromArgb(255, 254, 254, 254);
            TransparencyKey = BackColor;
            HideGlass();
            NativeMethods.ShowWithoutActivate(this);
        }

        protected override void Dispose(bool disposing) {
            if (disposing)
                Unbind();

            base.Dispose(disposing);
        }

        #region Properties




        protected override CreateParams CreateParams {
            get {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x20;
                cp.ExStyle |= 0x80;
                return cp;
            }
        }

        #endregion

        #region Commands




        public void Bind(ObjectListView olv, IOverlay overlay) {
            if (objectListView != null)
                Unbind();

            objectListView = olv;
            Overlay = overlay;
            mdiClient = null;
            mdiOwner = null;

            if (objectListView == null)
                return;



            objectListView.Disposed += new EventHandler(objectListView_Disposed);
            objectListView.LocationChanged += new EventHandler(objectListView_LocationChanged);
            objectListView.SizeChanged += new EventHandler(objectListView_SizeChanged);
            objectListView.VisibleChanged += new EventHandler(objectListView_VisibleChanged);
            objectListView.ParentChanged += new EventHandler(objectListView_ParentChanged);


            if (ancestors == null)
                ancestors = new List<Control>();
            Control parent = objectListView.Parent;
            while (parent != null) {
                ancestors.Add(parent);
                parent = parent.Parent;
            } 


            foreach (Control ancestor in ancestors) {
                ancestor.ParentChanged += new EventHandler(objectListView_ParentChanged);
                if (ancestor is TabControl tabControl) {
                    tabControl.Selected += new TabControlEventHandler(tabControl_Selected);
                }
            }


            Owner = objectListView.FindForm();
            myOwner = Owner;
            if (Owner != null) {
                Owner.LocationChanged += new EventHandler(Owner_LocationChanged);
                Owner.SizeChanged += new EventHandler(Owner_SizeChanged);
                Owner.ResizeBegin += new EventHandler(Owner_ResizeBegin);
                Owner.ResizeEnd += new EventHandler(Owner_ResizeEnd);
                if (Owner.TopMost) {


                    NativeMethods.MakeTopMost(this);
                }


                mdiOwner = Owner.MdiParent;
                if (mdiOwner != null) {
                    mdiOwner.LocationChanged += new EventHandler(Owner_LocationChanged);
                    mdiOwner.SizeChanged += new EventHandler(Owner_SizeChanged);
                    mdiOwner.ResizeBegin += new EventHandler(Owner_ResizeBegin);
                    mdiOwner.ResizeEnd += new EventHandler(Owner_ResizeEnd);


                    foreach (Control c in mdiOwner.Controls) {
                        mdiClient = c as MdiClient;
                        if (mdiClient != null) {
                            break;
                        }
                    }
                    if (mdiClient != null) {
                        mdiClient.ClientSizeChanged += new EventHandler(myMdiClient_ClientSizeChanged);
                    }
                }
            }

            UpdateTransparency();
        }

        void myMdiClient_ClientSizeChanged(object sender, EventArgs e) {
            RecalculateBounds();
            Invalidate();
        }




        public void HideGlass() {
            if (!isGlassShown)
                return;
            isGlassShown = false;
            Bounds = new Rectangle(-10000, -10000, 1, 1);
        }








        public void ShowGlass() {
            if (isGlassShown || isDuringResizeSequence)
                return;

            isGlassShown = true;
            RecalculateBounds();
        }








        public void Unbind() {
            if (objectListView != null) {
                objectListView.Disposed -= new EventHandler(objectListView_Disposed);
                objectListView.LocationChanged -= new EventHandler(objectListView_LocationChanged);
                objectListView.SizeChanged -= new EventHandler(objectListView_SizeChanged);
                objectListView.VisibleChanged -= new EventHandler(objectListView_VisibleChanged);
                objectListView.ParentChanged -= new EventHandler(objectListView_ParentChanged);
                objectListView = null;
            }

            if (ancestors != null) {
                foreach (Control parent in ancestors) {
                    parent.ParentChanged -= new EventHandler(objectListView_ParentChanged);
                    if (parent is TabControl tabControl) {
                        tabControl.Selected -= new TabControlEventHandler(tabControl_Selected);
                    }
                }
                ancestors = null;
            }

            if (myOwner != null) {
                myOwner.LocationChanged -= new EventHandler(Owner_LocationChanged);
                myOwner.SizeChanged -= new EventHandler(Owner_SizeChanged);
                myOwner.ResizeBegin -= new EventHandler(Owner_ResizeBegin);
                myOwner.ResizeEnd -= new EventHandler(Owner_ResizeEnd);
                myOwner = null;
            }

            if (mdiOwner != null) {
                mdiOwner.LocationChanged -= new EventHandler(Owner_LocationChanged);
                mdiOwner.SizeChanged -= new EventHandler(Owner_SizeChanged);
                mdiOwner.ResizeBegin -= new EventHandler(Owner_ResizeBegin);
                mdiOwner.ResizeEnd -= new EventHandler(Owner_ResizeEnd);
                mdiOwner = null;
            }

            if (mdiClient != null) {
                mdiClient.ClientSizeChanged -= new EventHandler(myMdiClient_ClientSizeChanged);
                mdiClient = null;
            }
        }

        #endregion

        #region Event Handlers

        void objectListView_Disposed(object sender, EventArgs e) {
            Unbind();
        }






        void Owner_ResizeBegin(object sender, EventArgs e) {



            isDuringResizeSequence = true;
            wasGlassShownBeforeResize = isGlassShown;
        }






        void Owner_ResizeEnd(object sender, EventArgs e) {
            isDuringResizeSequence = false;
            if (wasGlassShownBeforeResize)
                ShowGlass();
        }






        void Owner_LocationChanged(object sender, EventArgs e) {
            if (mdiOwner != null)
                HideGlass();
            else
                RecalculateBounds();
        }






        void Owner_SizeChanged(object sender, EventArgs e) {
            HideGlass();
        }








        void objectListView_LocationChanged(object sender, EventArgs e) {
            if (isGlassShown) {
                RecalculateBounds();
            }
        }







        void objectListView_SizeChanged(object sender, EventArgs e) {




        }









        void tabControl_Selected(object sender, TabControlEventArgs e) {
            HideGlass();
        }







        void objectListView_ParentChanged(object sender, EventArgs e) {
            ObjectListView olv = objectListView;
            IOverlay overlay = Overlay;
            Unbind();
            Bind(olv, overlay);
        }







        void objectListView_VisibleChanged(object sender, EventArgs e) {
            if (objectListView.Visible)
                ShowGlass();
            else
                HideGlass();
        }

        #endregion

        #region Implementation

        protected override void OnPaint(PaintEventArgs e) {
            if (objectListView == null || Overlay == null)
                return;

            Graphics g = e.Graphics;
            g.TextRenderingHint = ObjectListView.TextRenderingHint;
            g.SmoothingMode = ObjectListView.SmoothingMode;



            if (mdiClient != null) {
                Rectangle r = mdiClient.RectangleToScreen(mdiClient.ClientRectangle);
                Rectangle r2 = objectListView.RectangleToClient(r);
                g.SetClip(r2, System.Drawing.Drawing2D.CombineMode.Intersect);
            }

            Overlay.Draw(objectListView, g, objectListView.ClientRectangle);
        }

        protected void RecalculateBounds() {
            if (!isGlassShown)
                return;

            Rectangle rect = objectListView.ClientRectangle;
            rect.X = 0;
            rect.Y = 0;
            Bounds = objectListView.RectangleToScreen(rect);
        }

        internal void UpdateTransparency() {
            if (Overlay is not ITransparentOverlay transparentOverlay)
                Opacity = objectListView.OverlayTransparency / 255.0f;
            else
                Opacity = transparentOverlay.Transparency / 255.0f;
        }

        protected override void WndProc(ref Message m) {
            const int WM_NCHITTEST = 132;
            const int HTTRANSPARENT = -1;
            switch (m.Msg) {

                case WM_NCHITTEST:
                    m.Result = (IntPtr)HTTRANSPARENT;
                    break;
            }
            base.WndProc(ref m);
        }

        #endregion
        
        #region Implementation variables

        internal IOverlay Overlay;

        #endregion

        #region Private variables

        private ObjectListView objectListView;
        private bool isDuringResizeSequence;
        private bool isGlassShown;
        private bool wasGlassShownBeforeResize;


        private Form myOwner;
        private Form mdiOwner;
        private List<Control> ancestors;
        MdiClient mdiClient;

        #endregion

    }
}
