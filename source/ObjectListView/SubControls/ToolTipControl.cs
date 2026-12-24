/*
 * ToolTipControl - A limited wrapper around a Windows tooltip control
 *
 * For some reason, the ToolTip class in the .NET framework is implemented in a significantly
 * different manner to other controls. For our purposes, the worst of these problems
 * is that we cannot get the Handle, so we cannot send Windows level messages to the control.
 * 
 * Author: Phillip Piper
 * Date: 2009-05-17 7:22PM 
 *
 * Change log:
 * v2.3
 * 2009-06-13  JPP  - Moved ToolTipShowingEventArgs to Events.cs
 * v2.2
 * 2009-06-06  JPP  - Fixed some Vista specific problems
 * 2009-05-17  JPP  - Initial version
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
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace BrightIdeasSoftware
{



    public class ToolTipControl : NativeWindow
    {
        #region Constants




        public enum StandardIcons
        {



            None = 0,




            Info = 1,




            Warning = 2,




            Error = 3,




            InfoLarge = 4,




            WarningLarge = 5,




            ErrorLarge = 6
        }

        const int GWL_STYLE = -16;
        const int WM_GETFONT = 0x31;
        const int WM_SETFONT = 0x30;
        const int WS_BORDER = 0x800000;
        const int WS_EX_TOPMOST = 8;

        const int TTM_ADDTOOL = 0x432;
        const int TTM_ADJUSTRECT = 0x400 + 31;
        const int TTM_DELTOOL = 0x433;
        const int TTM_GETBUBBLESIZE = 0x400 + 30;
        const int TTM_GETCURRENTTOOL = 0x400 + 59;
        const int TTM_GETTIPBKCOLOR = 0x400 + 22;
        const int TTM_GETTIPTEXTCOLOR = 0x400 + 23;
        const int TTM_GETDELAYTIME = 0x400 + 21;
        const int TTM_NEWTOOLRECT = 0x400 + 52;
        const int TTM_POP = 0x41c;
        const int TTM_SETDELAYTIME = 0x400 + 3;
        const int TTM_SETMAXTIPWIDTH = 0x400 + 24;
        const int TTM_SETTIPBKCOLOR = 0x400 + 19;
        const int TTM_SETTIPTEXTCOLOR = 0x400 + 20;
        const int TTM_SETTITLE = 0x400 + 33;
        const int TTM_SETTOOLINFO = 0x400 + 54;

        const int TTF_IDISHWND = 1;

        const int TTF_CENTERTIP = 2;
        const int TTF_RTLREADING = 4;
        const int TTF_SUBCLASS = 0x10;


        const int TTF_PARSELINKS = 0x1000;

        const int TTS_NOPREFIX = 2;
        const int TTS_BALLOON = 0x40;
        const int TTS_USEVISUALSTYLE = 0x100;

        const int TTN_FIRST = -520;




        public const int TTN_SHOW = (TTN_FIRST - 1);




        public const int TTN_POP = (TTN_FIRST - 2);




        public const int TTN_LINKCLICK = (TTN_FIRST - 3);




        public const int TTN_GETDISPINFO = (TTN_FIRST - 10);

        const int TTDT_AUTOMATIC = 0;
        const int TTDT_RESHOW = 1;
        const int TTDT_AUTOPOP = 2;
        const int TTDT_INITIAL = 3;

        #endregion

        #region Properties




        internal int WindowStyle {
            get {
                return (int)NativeMethods.GetWindowLong(Handle, GWL_STYLE);
            }
            set {
                NativeMethods.SetWindowLong(Handle, GWL_STYLE, value);
            }
        }




        public bool IsBalloon {
            get {
                return (WindowStyle & TTS_BALLOON) == TTS_BALLOON;
            }
            set {
                if (IsBalloon == value)
                    return;

                int windowStyle = WindowStyle;
                if (value) {
                    windowStyle |= (TTS_BALLOON | TTS_USEVISUALSTYLE);

                    if (!ObjectListView.IsVistaOrLater)
                        windowStyle &= ~WS_BORDER; 
                } else {
                    windowStyle &= ~(TTS_BALLOON | TTS_USEVISUALSTYLE);
                    if (!ObjectListView.IsVistaOrLater) {
                        if (hasBorder)
                            windowStyle |= WS_BORDER;
                        else
                            windowStyle &= ~WS_BORDER;
                    }
                }
                WindowStyle = windowStyle;
            }
        }




        public bool HasBorder {
            get {
                return hasBorder;
            }
            set {
                if (hasBorder == value)
                    return;

                if (value) {
                    WindowStyle |= WS_BORDER;
                } else {
                    WindowStyle &= ~WS_BORDER;
                }
            }
        }
        private bool hasBorder = true;




        public Color BackColor {
            get {
                int color = (int)NativeMethods.SendMessage(Handle, TTM_GETTIPBKCOLOR, 0, 0);
                return ColorTranslator.FromWin32(color);
            }
            set {


                if (!ObjectListView.IsVistaOrLater) {
                    int color = ColorTranslator.ToWin32(value);
                    NativeMethods.SendMessage(Handle, TTM_SETTIPBKCOLOR, color, 0);

                }
            }
        }




        public Color ForeColor {
            get {
                int color = (int)NativeMethods.SendMessage(Handle, TTM_GETTIPTEXTCOLOR, 0, 0);
                return ColorTranslator.FromWin32(color);
            }
            set {


                if (!ObjectListView.IsVistaOrLater) {
                    int color = ColorTranslator.ToWin32(value);
                    NativeMethods.SendMessage(Handle, TTM_SETTIPTEXTCOLOR, color, 0);
                }
            }
        }




        public string Title {
            get {
                return title;
            }
            set {
                if (String.IsNullOrEmpty(value))
                    title = String.Empty;
                else
                    if (value.Length >= 100)
                        title = value.Substring(0, 99);
                    else
                        title = value;
                NativeMethods.SendMessageString(Handle, TTM_SETTITLE, (int)standardIcon, title);
            }
        }
        private string title;




        public StandardIcons StandardIcon {
            get {
                return standardIcon;
            }
            set {
                standardIcon = value;
                NativeMethods.SendMessageString(Handle, TTM_SETTITLE, (int)standardIcon, title);
            }
        }
        private StandardIcons standardIcon;






        public Font Font {
            get {
                IntPtr hfont = NativeMethods.SendMessage(Handle, WM_GETFONT, 0, 0);
                if (hfont == IntPtr.Zero)
                    return Control.DefaultFont;
                else
                    return Font.FromHfont(hfont);
            }
            set {
                Font newFont = value ?? Control.DefaultFont;
                if (newFont == font)
                    return;

                font = newFont;
                IntPtr hfont = font.ToHfont();
                NativeMethods.SendMessage(Handle, WM_SETFONT, hfont, 0);
            }
        }
        private Font font;





        public int AutoPopDelay {
            get { return GetDelayTime(TTDT_AUTOPOP); }
            set { SetDelayTime(TTDT_AUTOPOP, value); }
        }




        public int InitialDelay {
            get { return GetDelayTime(TTDT_INITIAL); }
            set { SetDelayTime(TTDT_INITIAL, value); }
        }




        public int ReshowDelay {
            get { return GetDelayTime(TTDT_RESHOW); }
            set { SetDelayTime(TTDT_RESHOW, value); }
        }

        private int GetDelayTime(int which) {
            return (int)NativeMethods.SendMessage(Handle, TTM_GETDELAYTIME, which, 0);
        }

        private void SetDelayTime(int which, int value) {
            NativeMethods.SendMessage(Handle, TTM_SETDELAYTIME, which, value);
        }

        #endregion

        #region Commands






        public void Create(IntPtr parentHandle) {
            if (Handle != IntPtr.Zero)
                return;

            CreateParams cp = new CreateParams();
            cp.ClassName = "tooltips_class32";
            cp.Style = TTS_NOPREFIX;
            cp.ExStyle = WS_EX_TOPMOST;
            cp.Parent = parentHandle;
            CreateHandle(cp);
            

            SetMaxWidth();
        }









        public void PushSettings() {

            if (settings != null)
                return;
            settings = new Hashtable();
            settings["IsBalloon"] = IsBalloon;
            settings["HasBorder"] = HasBorder;
            settings["BackColor"] = BackColor;
            settings["ForeColor"] = ForeColor;
            settings["Title"] = Title;
            settings["StandardIcon"] = StandardIcon;
            settings["AutoPopDelay"] = AutoPopDelay;
            settings["InitialDelay"] = InitialDelay;
            settings["ReshowDelay"] = ReshowDelay;
            settings["Font"] = Font;
        }
        private Hashtable settings;





        public void PopSettings() {
            if (settings == null)
                return;

            IsBalloon = (bool)settings["IsBalloon"];
            HasBorder = (bool)settings["HasBorder"];
            BackColor = (Color)settings["BackColor"];
            ForeColor = (Color)settings["ForeColor"];
            Title = (string)settings["Title"];
            StandardIcon = (StandardIcons)settings["StandardIcon"];
            AutoPopDelay = (int)settings["AutoPopDelay"];
            InitialDelay = (int)settings["InitialDelay"];
            ReshowDelay = (int)settings["ReshowDelay"];
            Font = (Font)settings["Font"];

            settings = null;
        }





        public void AddTool(IWin32Window window) {
            NativeMethods.TOOLINFO lParam = MakeToolInfoStruct(window);
            NativeMethods.SendMessageTOOLINFO(Handle, TTM_ADDTOOL, 0, lParam);
        }





        public void PopToolTip(IWin32Window window) {
            NativeMethods.SendMessage(Handle, TTM_POP, 0, 0);
        }




















        public void RemoveToolTip(IWin32Window window) {
            NativeMethods.TOOLINFO lParam = MakeToolInfoStruct(window);
            NativeMethods.SendMessageTOOLINFO(Handle, TTM_DELTOOL, 0, lParam);
        }




        public void SetMaxWidth() {
            SetMaxWidth(SystemInformation.MaxWindowTrackSize.Width);
        }





        public void SetMaxWidth(int maxWidth) {
            NativeMethods.SendMessage(Handle, TTM_SETMAXTIPWIDTH, 0, maxWidth);
        }

        #endregion

        #region Implementation






        private NativeMethods.TOOLINFO MakeToolInfoStruct(IWin32Window window) {

            NativeMethods.TOOLINFO toolinfo_tooltip = new NativeMethods.TOOLINFO();
            toolinfo_tooltip.hwnd = window.Handle;
            toolinfo_tooltip.uFlags = TTF_IDISHWND | TTF_SUBCLASS;
            toolinfo_tooltip.uId = window.Handle;
            toolinfo_tooltip.lpszText = (IntPtr)(-1);

            return toolinfo_tooltip;
        }






        protected virtual bool HandleNotify(ref Message msg) {










            return false;
        }






        public virtual bool HandleGetDispInfo(ref Message msg) {

            SetMaxWidth();
            ToolTipShowingEventArgs args = new ToolTipShowingEventArgs();
            args.ToolTipControl = this;
            OnShowing(args);
            if (String.IsNullOrEmpty(args.Text))
                return false;

            ApplyEventFormatting(args);

            NativeMethods.NMTTDISPINFO dispInfo = (NativeMethods.NMTTDISPINFO)msg.GetLParam(typeof(NativeMethods.NMTTDISPINFO));
            dispInfo.lpszText = args.Text;
            dispInfo.hinst = IntPtr.Zero;
            if (args.RightToLeft == RightToLeft.Yes)
                dispInfo.uFlags |= TTF_RTLREADING;
            Marshal.StructureToPtr(dispInfo, msg.LParam, false);

            return true;
        }

        private void ApplyEventFormatting(ToolTipShowingEventArgs args) {
            if (!args.IsBalloon.HasValue &&
                !args.BackColor.HasValue &&
                !args.ForeColor.HasValue &&
                args.Title == null &&
                !args.StandardIcon.HasValue &&
                !args.AutoPopDelay.HasValue &&
                args.Font == null)
                return;

            PushSettings();
            if (args.IsBalloon.HasValue)
                IsBalloon = args.IsBalloon.Value;
            if (args.BackColor.HasValue)
                BackColor = args.BackColor.Value;
            if (args.ForeColor.HasValue)
                ForeColor = args.ForeColor.Value;
            if (args.StandardIcon.HasValue)
                StandardIcon = args.StandardIcon.Value;
            if (args.AutoPopDelay.HasValue)
                AutoPopDelay = args.AutoPopDelay.Value;
            if (args.Font != null)
                Font = args.Font;
            if (args.Title != null)
                Title = args.Title;
        }







        public virtual bool HandleLinkClick(ref Message msg) {

            return false;
        }







        public virtual bool HandlePop(ref Message msg) {

            PopSettings();
            return true;
        }







        public virtual bool HandleShow(ref Message msg) {

            return false;
        }






        protected virtual bool HandleReflectNotify(ref Message msg) {

            NativeMethods.NMHEADER nmheader = (NativeMethods.NMHEADER)msg.GetLParam(typeof(NativeMethods.NMHEADER));
            switch (nmheader.nhdr.code) {
                case TTN_SHOW:

                    if (HandleShow(ref msg))
                        return true;
                    break;
                case TTN_POP:

                    if (HandlePop(ref msg))
                        return true;
                    break;
                case TTN_LINKCLICK:

                    if (HandleLinkClick(ref msg))
                        return true;
                    break;
                case TTN_GETDISPINFO:

                    if (HandleGetDispInfo(ref msg))
                        return true;
                    break;
            }

            return false;
        }





        override protected void WndProc(ref Message msg) {

            switch (msg.Msg) {
                case 0x4E:
                    if (!HandleNotify(ref msg))
                        return;
                    break;

                case 0x204E:
                    if (!HandleReflectNotify(ref msg))
                        return;
                    break;
            }

            base.WndProc(ref msg);
        }

        #endregion

        #region Events




        public event EventHandler<ToolTipShowingEventArgs> Showing;




        public event EventHandler<EventArgs> Pop;





        protected virtual void OnShowing(ToolTipShowingEventArgs e) {
            if (Showing != null)
                Showing(this, e);
        }





        protected virtual void OnPop(EventArgs e) {
            if (Pop != null)
                Pop(this, e);
        }

        #endregion
    }

}