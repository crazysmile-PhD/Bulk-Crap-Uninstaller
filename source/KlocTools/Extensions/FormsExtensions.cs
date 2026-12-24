/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Klocman.Extensions
{
    public static class FormsExtensions
    {




        private const int WM_SETREDRAW = 11;





        public static void BeginControlUpdate(this Control control)
        {
            var msgSuspendUpdate = Message.Create(control.Handle, WM_SETREDRAW, IntPtr.Zero,
                IntPtr.Zero);

            var window = NativeWindow.FromHandle(control.Handle);
            window.DefWndProc(ref msgSuspendUpdate);
        }




        public static void ShowAndMoveToTop(this Form targetForm)
        {
            targetForm.WindowState = FormWindowState.Minimized;
            targetForm.Show();
            targetForm.WindowState = FormWindowState.Normal;
        }







        public static void CenterToForm(this Form thisForm, Form targetForm)
        {
            thisForm.StartPosition = FormStartPosition.Manual;
            thisForm.Location = new Point(targetForm.Location.X + (targetForm.Width - thisForm.Width) / 2,
                targetForm.Location.Y + (targetForm.Height - thisForm.Height) / 2);
        }





        public static void EndControlUpdate(this Control control)
        {

            var wparam = new IntPtr(1);
            var msgResumeUpdate = Message.Create(control.Handle, WM_SETREDRAW, wparam,
                IntPtr.Zero);

            var window = NativeWindow.FromHandle(control.Handle);
            window.DefWndProc(ref msgResumeUpdate);
            control.Invalidate();
            control.Refresh();
        }





        public static IEnumerable<Control> GetAllChildren(this Control control)
        {
            var controls = control.Controls.Cast<Control>().ToList();
            return controls.SelectMany(GetAllChildren).Concat(controls);
        }









        public static IEnumerable<Control> GetAllChildren(this Control control, Func<Control, bool> predicate)
        {
            var controls = control.Controls.Cast<Control>().Where(predicate).ToList();
            return controls.SelectMany(ctrl => GetAllChildren(ctrl, predicate)).Concat(controls);
        }

        public static IEnumerable<Component> GetComponents(this Form form)
        {
            return
                from field in
                    form.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                where typeof(Component).IsAssignableFrom(field.FieldType)
                let component = (Component)field.GetValue(form)
                where component != null
                select component;
        }







        public static bool IsChildOf(this Control c, Control parent)
        {
            if (c == null) throw new NullReferenceException();
            if (parent == null) throw new ArgumentNullException(nameof(parent));

            while (true)
            {
                if (c.Parent == null) return false;
                if (c.Parent == parent) return true;
                c = c.Parent;
            }
        }









        public static void SafeInvoke(this Control obj, Action action)
        {
            if (action == null)
                throw new ArgumentNullException(nameof(action));
            if (obj == null)
                throw new ArgumentNullException(nameof(obj));

            if (!obj.IsDisposed && !obj.Disposing)
            {
                if (obj.InvokeRequired)
                {
                    try
                    {
                        obj.Invoke(action);
                    }
                    catch (ObjectDisposedException) { }
                    catch (InvalidOperationException) { }
                    catch (InvalidAsynchronousStateException) { }
                }
                else
                {
                    action();
                }
            }
        }







        public static bool ExtendAeroFrameInwards(this Form f, Padding insetMargins)
        {
            var margins = new NativeMethods.MARGINS
            {
                cxLeftWidth = insetMargins.Left,
                cxRightWidth = insetMargins.Right,
                cyTopHeight = insetMargins.Top,
                cyBottomHeight = insetMargins.Bottom
            };

            var result = NativeMethods.DwmExtendFrameIntoClientArea(f.Handle, ref margins);
            return result == 0;
        }





        public static void SetDoubleBuffered(this Control c, bool enabled)
        {
            if (SystemInformation.TerminalServerSession)
                return;

            var aProp = typeof(Control).GetProperty("DoubleBuffered", BindingFlags.NonPublic | BindingFlags.Instance);

            if (aProp != null)
                aProp.SetValue(c, enabled, null);
        }







        public static string ToLetterOrNumberString(this Keys keyVal)
        {
            string keyName = null;

            if (keyVal >= Keys.A && keyVal <= Keys.Z)
            {
                keyName = keyVal.ToString();
            }
            else
            {
                var temp = keyVal.ToNumber();
                if (temp >= 0)
                    keyName = temp.ToString();
            }
            return keyName;
        }




        public static int ToNumber(this Keys keyVal)
        {
            var value = -1;
            if (keyVal >= Keys.D0 && keyVal <= Keys.D9)
            {
                value = keyVal - Keys.D0;
            }
            else if (keyVal >= Keys.NumPad0 && keyVal <= Keys.NumPad9)
            {
                value = keyVal - Keys.NumPad0;
            }
            return value;
        }




        public static int GetBorderHeight(this Form f)
        {
            var screenRectangle = f.RectangleToScreen(f.ClientRectangle);
            return screenRectangle.Top - f.Top;
        }




        public static int GetBorderWidth(this Form f)
        {
            var screenRectangle = f.RectangleToScreen(f.ClientRectangle);
            return screenRectangle.Left - f.Left;
        }




        public static void MoveCloseToCursor(this Form form)
        {
            var screen = Screen.FromPoint(Control.MousePosition).WorkingArea;
            var x = Math.Max(Math.Min(Control.MousePosition.X - form.Width / 2, screen.X + screen.Width - form.Width),
                screen.X);
            var y = Math.Max(Math.Min(Control.MousePosition.Y - form.Height / 2, screen.Y + screen.Height - form.Height),
                screen.Y);
            form.Location = new Point(x, y);
        }

        private static class NativeMethods
        {
            [DllImport("dwmapi.dll")]
            public static extern int DwmExtendFrameIntoClientArea(
                IntPtr hWnd,
                ref MARGINS pMarInset
                );

            [StructLayout(LayoutKind.Sequential)]
            public struct MARGINS
            {
                public int cxLeftWidth;
                public int cxRightWidth;
                public int cyTopHeight;
                public int cyBottomHeight;
            }
        }
    }
}