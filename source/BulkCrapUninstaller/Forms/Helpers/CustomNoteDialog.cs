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
        private readonly bool _mixed;
        private bool _clearAll;

        public CustomNoteDialog(string appName, string existingNote, Func<string, bool> save,
            string? coverage = null, bool canSave = true, string? clearAllLabel = null)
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
                var gap = LogicalToDeviceUnits(8);
                var offset = message.PreferredSize.Height + gap;
                if (clearAllLabel != null && canSave)
                {
                    _mixed = true;
                    var clearAll = new CheckBox
                    {
                        AutoSize = true, UseMnemonic = false, Text = clearAllLabel, TabIndex = 1,
                        Location = new Point(txtNote.Left, txtNote.Top + offset),
                        MaximumSize = new Size(txtNote.Width, 0)
                    };
                    btnOk.TabIndex = 2;
                    btnCancel.TabIndex = 3;
                    clearAll.CheckedChanged += (_, _) =>
                    {
                        _clearAll = clearAll.Checked;
                        txtNote.ReadOnly = _clearAll;
                    };
                    Controls.Add(clearAll);
                    offset += clearAll.PreferredSize.Height + gap;
                }
                Height += offset;
                txtNote.Top += offset;
                txtNote.Height -= offset;
                MinimumSize = Size;
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (e.Cancel || DialogResult != DialogResult.OK) return;

            // A blank mixed selection means leave each note alone, even after undo.
            if (_mixed && !_clearAll && NoteText.Length == 0) return;
            e.Cancel = !btnOk.Enabled || !_save(_clearAll ? string.Empty : NoteText);
        }
    }
}
