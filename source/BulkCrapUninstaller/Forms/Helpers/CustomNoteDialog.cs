using System;
using System.ComponentModel;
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

        public CustomNoteDialog(string appName, string existingNote, Func<string, bool> save)
        {
            InitializeComponent();
            _save = save;
            this.Text = this.Text + appName;
            this.NoteText = existingNote;
            this.StartPosition = FormStartPosition.CenterParent;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (!e.Cancel && DialogResult == DialogResult.OK)
                e.Cancel = !_save(NoteText);
        }
    }
}
