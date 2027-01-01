using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using BulkCrapUninstaller.Forms;
using BulkCrapUninstaller.Properties;
using Klocman;
using UninstallTools;

namespace BulkCrapUninstaller.Functions.ApplicationList
{
    internal static class DesktopNoteUpdates
    {
        internal static CustomNoteDialog CreateEditor(IReadOnlyList<ApplicationUninstallerEntry> selectedUninstallers,
            Func<IReadOnlySet<string>, string, bool> save)
        {
            var writable = selectedUninstallers.Select(entry => (Entry: entry, Id: entry.GetCacheId()))
                .Where(row => !string.IsNullOrEmpty(row.Id)).ToArray();
            var ids = writable.Select(row => row.Id!).ToHashSet(StringComparer.Ordinal);
            var first = writable.FirstOrDefault().Entry?.CustomNote ?? string.Empty;
            var mixed = writable.Any(row => (row.Entry.CustomNote ?? string.Empty) != first);

            // Count selected rows, even when several rows share a single persisted ID.
            var coverage = string.Format(CultureInfo.CurrentCulture, CompositeFormat.Parse(Localisable.NoteCoverage),
                writable.Length, selectedUninstallers.Count);
            var title = selectedUninstallers.Count == 1 ? selectedUninstallers[0].DisplayName : Localisable.NoteSelectedItems;
            if (writable.Length != selectedUninstallers.Count)
                coverage += Environment.NewLine + Localisable.NoteNoIdentifier;
            if (mixed) coverage += Environment.NewLine + Localisable.NoteMixed;
            return new CustomNoteDialog(title, mixed ? string.Empty : first, text => save(ids, text),
                coverage, ids.Count != 0, mixed ? Localisable.NoteClearAll : null);
        }

        internal static bool TrySave(CustomNotesManager store, IReadOnlySet<string> editedIds, string text,
            IEnumerable<ApplicationUninstallerEntry> entries, Action<Exception> reportError)
        {
            IReadOnlyDictionary<string, string> snapshot;
            try { snapshot = store.SetNotes(editedIds, text, userEdit: true); }
            // XmlSerializer wraps malformed documents and unrepresentable characters
            // in InvalidOperationException. Keep this handler limited to the store call.
            catch (Exception ex) when (ExternalFailure.Path(ex) ||
                                       ex is InvalidDataException or XmlException or InvalidOperationException)
            {
                reportError(ex);
                return false;
            }

            ApplyEditedSnapshot(entries, snapshot, editedIds);
            return true;
        }

        internal static void ApplyEditedSnapshot(IEnumerable<ApplicationUninstallerEntry> entries,
            IReadOnlyDictionary<string, string> notes, IReadOnlySet<string> editedIds)
        {
            foreach (var entry in entries)
            {
                var id = entry.GetCacheId();
                if (id != null && notes.TryGetValue(id, out var note)) entry.CustomNote = note;
                else if (id != null && editedIds.Contains(id)) entry.CustomNote = string.Empty;
            }
        }
    }
}
