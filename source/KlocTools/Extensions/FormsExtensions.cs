/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Windows.Forms;

namespace Klocman.Extensions
{
    internal static class FormsExtensions
    {
        public static IEnumerable<Control> GetAllChildren(this Control control)
        {
            foreach (Control child in control.Controls)
            {
                yield return child;
                if (child.HasChildren)
                    foreach (var nested in child.GetAllChildren()) yield return nested;
            }
        }

        public static void SafeInvoke(this Control obj, Action action)
        {
            ArgumentNullException.ThrowIfNull(obj);
            ArgumentNullException.ThrowIfNull(action);
            if (obj.IsDisposed || obj.Disposing) return;
            if (!obj.InvokeRequired)
            {
                action();
                return;
            }
            try { obj.Invoke(action); }
            catch (InvalidOperationException) when (obj.IsDisposed || obj.Disposing || !obj.IsHandleCreated) { }
            catch (InvalidAsynchronousStateException) { }
        }

        public static string? ToLetterOrNumberString(this Keys keyVal)
        {
            if (keyVal is >= Keys.A and <= Keys.Z) return keyVal.ToString();
            var number = keyVal.ToNumber();
            return number >= 0 ? number.ToString(CultureInfo.InvariantCulture) : null;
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
    }
}
