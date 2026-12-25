#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using ModelList;
using UninstallTools;
using UninstallTools.Factory;

namespace BulkCrapUninstaller.Forms;

internal sealed class RelatedUninstallerAdder : UserControl
{
    private static readonly ComponentResourceManager Captions = new(typeof(RelatedUninstallerAdder));
    private readonly ModelListView<Candidate> _list = new()
    {
        Dock = DockStyle.Fill, ShowGroups = false, Virtualize = true, RowChecks = true, CheckOnRowClick = true,
        HideSelection = false, HeaderStyle = ColumnHeaderStyle.Nonclickable
    };

    internal sealed record Candidate(ApplicationUninstallerEntry Entry, string RelatedTo);

    internal RelatedUninstallerAdder()
    {
        _list.AccessibleName = Caption("olvColumnName");
        _list.EmptyListMsg = Caption("Empty");
        _list.AllColumns.Add(new() { Text = _list.AccessibleName, Width = LogicalToDeviceUnits(360), Value = row => row.Entry.DisplayName });
        _list.AllColumns.Add(new() { Text = Caption("olvColumnRelatedApps"), FillsFreeSpace = true, Value = row => row.RelatedTo });
        _list.RebuildColumns();
        Controls.Add(_list);
        Controls.Add(new Label
        {
            Text = Caption("labelInfo"), Dock = DockStyle.Top, Height = LogicalToDeviceUnits(56),
            TextAlign = System.Drawing.ContentAlignment.MiddleLeft, AutoEllipsis = true, UseMnemonic = false
        });
    }

    private static string Caption(string name) =>
        Captions.GetString(name + ".Text", CultureInfo.CurrentUICulture) ?? name;

    internal IEnumerable<ApplicationUninstallerEntry> Selected => _list.CheckedObjects.Select(row => row.Entry);
    internal void LoadCandidates(IReadOnlyList<Candidate> entries) => _list.SetObjects(entries);

    internal static List<Candidate> Find(IReadOnlyList<ApplicationUninstallerEntry> selected,
        IReadOnlyList<ApplicationUninstallerEntry> inventory, CancellationToken cancellation)
    {
        var seen = new HashSet<ApplicationUninstallerEntry>(selected, ReferenceEqualityComparer.Instance);
        var result = new List<Candidate>();
        foreach (var app in inventory)
        {
            cancellation.ThrowIfCancellationRequested();
            if (!seen.Add(app) || !app.IsValid || app.SystemComponent || app.IsProtected) continue;
            var matches = selected.Where(other => other.IsValid && ApplicationEntryTools.AreEntriesRelated(app, other, -3))
                .Select(other => other.DisplayName).ToArray();
            if (matches.Length > 0) result.Add(new Candidate(app, string.Join(", ", matches)));
        }
        result.Sort((a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.Entry.DisplayName, b.Entry.DisplayName));
        return result;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _list.Dispose();
        base.Dispose(disposing);
    }
}
