using System;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;

namespace BulkCrapUninstaller.Forms
{
    internal partial class CustomNoteDialog : Form
    {
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string NoteText
        {
            get => txtNote.Text;
            set => txtNote.Text = value;
        }

        private readonly Func<string, bool> _save;

        public CustomNoteDialog(string appName, string existingNote, Func<string, bool> save,
            string? coverage = null, bool canSave = true)
        {
            InitializeComponent();
            _save = save;
            this.Text = this.Text + appName;
            this.NoteText = existingNote;
            this.StartPosition = FormStartPosition.CenterParent;
            btnOk.Enabled = canSave;
            txtNote.ReadOnly = !canSave;
            if (!canSave) AcceptButton = null;
            if (!string.IsNullOrEmpty(coverage))
            {
                var message = new Label
                {
                    AutoSize = true, UseMnemonic = false, Text = coverage, Location = txtNote.Location,
                    MaximumSize = new Size(txtNote.Width, 0)
                };
                Controls.Add(message);
                var offset = message.PreferredSize.Height + LogicalToDeviceUnits(8);
                Height += offset;
                txtNote.Top += offset;
                txtNote.Height -= offset;
                MinimumSize = Size;
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (!e.Cancel && DialogResult == DialogResult.OK)
                e.Cancel = !btnOk.Enabled || !_save(NoteText);
        }
    }
}
