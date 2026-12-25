/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System.Windows.Forms;

namespace Klocman.Forms
{
    internal sealed partial class StringEditBox : Form
    {
        public StringEditBox()
        {
            InitializeComponent();
        }

        public static bool ShowDialog(string description, string title, string defaultText,
            string acceptButton, string cancelButton, out string result)
        {
            using (var instance = new StringEditBox())
            {
                instance.button1.Text = acceptButton;
                instance.button2.Text = cancelButton;
                instance.label1.Text = description;
                instance.Text = title;
                instance.textBox1.Text = defaultText;

                instance.ActiveControl = instance.textBox1;
                instance.textBox1.SelectAll();
                instance.Icon = Klocman.Forms.Tools.PremadeDialogs.DefaultOwner?.Icon;
                var accepted = instance.ShowDialog(Klocman.Forms.Tools.PremadeDialogs.DefaultOwner) == DialogResult.OK;
                result = accepted ? instance.textBox1.Text : defaultText;
                return accepted;
            }
        }
    }
}
