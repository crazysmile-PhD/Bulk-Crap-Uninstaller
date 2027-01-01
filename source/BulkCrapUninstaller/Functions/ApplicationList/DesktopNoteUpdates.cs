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
            Func<IReadOnlyDictionary<string, string>, string, bool> save)
        {
            var writable = selectedUninstallers.Select(entry => (Entry: entry, Id: entry.GetCacheId()))
                .Where(row => !string.IsNullOrEmpty(row.Id)).ToArray();
            var original = writable.DistinctBy(row => row.Id)
                .ToDictionary(row => row.Id!, row => row.Entry.CustomNote ?? string.Empty, StringComparer.Ordinal);
            var first = writable.FirstOrDefault().Entry?.CustomNote ?? string.Empty;
            var mixed = writable.Any(row => (row.Entry.CustomNote ?? string.Empty) != first);

            // Count selected rows, even when several rows share a single persisted ID.
            var coverage = string.Format(CultureInfo.CurrentCulture, CompositeFormat.Parse(Localisable.NoteCoverage),
                writable.Length, selectedUninstallers.Count);
            var title = selectedUninstallers.Count == 1 ? selectedUninstallers[0].DisplayName : Localisable.NoteSelectedItems;
            if (writable.Length != selectedUninstallers.Count)
                coverage += Environment.NewLine + Localisable.NoteNoIdentifier;
            if (mixed) coverage += Environment.NewLine + Localisable.NoteMixed;
            return new CustomNoteDialog(title, mixed ? string.Empty : first, text => save(original, text),
                coverage, original.Count != 0, mixed ? Localisable.NoteClearAll : null);
        }

        internal static bool TrySave(CustomNotesManager store, IReadOnlyDictionary<string, string> original, string text,
            IEnumerable<ApplicationUninstallerEntry> entries, Action<Exception> reportError)
        {
            if (original.Values.All(value => value == text)) return true;

            IReadOnlyDictionary<string, string> snapshot;
            try { snapshot = store.EditNotes(original, text); }
            // XmlSerializer wraps malformed documents and unrepresentable characters
            // in InvalidOperationException. Keep this handler limited to the store call.
            catch (Exception ex) when (ExternalFailure.Path(ex) ||
                                       ex is InvalidDataException or XmlException or InvalidOperationException)
            {
                reportError(ex);
                return false;
            }

            CustomNotesManager.ApplySnapshot(entries, snapshot, original);
            return true;
        }
    }
}
