/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System.Drawing;
using System.Windows.Forms;

namespace Klocman.Extensions
{
    public static class RichTextBoxExtensions
    {






        public static void AppendText(this RichTextBox box, string text, Color color)
        {
            box.SuspendLayout();


            var start = box.SelectionStart;
            var length = box.SelectionLength;
            var prevColor = box.SelectionColor;


            box.SelectionStart = box.TextLength;
            box.SelectionLength = 0;
            box.SelectionColor = color;
            box.AppendText(text);


            box.SelectionStart = start;
            box.SelectionLength = length;
            box.SelectionColor = prevColor;

            box.ResumeLayout();
        }
    }
}