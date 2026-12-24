using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using BulkCrapUninstaller.Functions;
using UninstallTools.Uninstaller;

namespace BulkCrapUninstaller.Forms
{
    public partial class UninstallConfirmation : UserControl
    {
        public UninstallConfirmation()
        {
            InitializeComponent();

            olvColumnEnabled.Value = rowObject => rowObject.Enabled;
            olvColumnEnabled.SetChecked = (rowObject, value) => rowObject.Enabled = value;

            olvColumnQuiet.Value = rowObject => rowObject.Entry.IsSilentPossible;
            olvColumnQuiet.SetChecked = (rowObject, value) =>
            {
                var entry = rowObject.Entry;
                entry.IsSilentPossible = value && entry.UninstallerEntry.QuietUninstallPossible;
            };

            olvColumnInstallLocation.Value =
                rowObject => rowObject.Entry.UninstallerEntry.InstallLocation;
            olvColumnName.Value = rowObject => rowObject.Entry.UninstallerEntry.DisplayName;

            objectListView1.CanReorderRows = true;
            objectListView1.HeaderStyle = ColumnHeaderStyle.Nonclickable;
        }

        private IEnumerable<ConfirmationEntry> Entries => objectListView1.Objects;

        private void buttonSort_Click(object sender, EventArgs e)
        {
            objectListView1.Rows.Primary = null;
            var results = AppUninstaller.SortIntelligently(Entries, entry => entry.Entry);
            objectListView1.SetObjects(results.ToList());
        }

        public IEnumerable<BulkUninstallEntry> GetResults()
        {
            return Entries.Where(x => x.Enabled).Select(x => x.Entry);
        }

        public void SetRelatedApps(IEnumerable<BulkUninstallEntry> items)
        {
            var entries = items.Select(x => new ConfirmationEntry(x));

            objectListView1.SetObjects(entries.ToList());
        }

        private sealed class ConfirmationEntry
        {
            public ConfirmationEntry(BulkUninstallEntry entry)
            {
                Entry = entry;
                Enabled = true;
            }

            public bool Enabled { get; set; }

            public BulkUninstallEntry Entry { get; }
        }
    }
}