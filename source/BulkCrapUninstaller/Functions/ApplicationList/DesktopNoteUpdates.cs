using System.Collections.Generic;
using UninstallTools;

namespace BulkCrapUninstaller.Functions.ApplicationList
{
    internal static class DesktopNoteUpdates
    {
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
