using System;
using System.IO;
using System.Xml;
using Klocman;
using System.Collections.Generic;
using UninstallTools;

namespace BulkCrapUninstaller.Functions.ApplicationList
{
    internal static class DesktopNoteUpdates
    {
        internal static bool TrySave(CustomNotesManager store, IReadOnlySet<string> editedIds, string text,
            IEnumerable<ApplicationUninstallerEntry> entries, Action<Exception> reportError)
        {
            IReadOnlyDictionary<string, string> snapshot;
            try { snapshot = store.SetNotes(editedIds, text); }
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
