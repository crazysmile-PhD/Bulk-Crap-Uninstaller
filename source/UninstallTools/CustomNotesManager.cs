using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Klocman.Tools;

namespace UninstallTools
{
    public static class CustomNotesManager
    {
        private static readonly string NotesFilePath = Path.Combine(UninstallToolsGlobalConfig.AssemblyLocation, "CustomNotes.xml");
        private static readonly object NotesLock = new();
        private static Dictionary<string, string> _notesCache = new Dictionary<string, string>();

        static CustomNotesManager()
        {
            if (File.Exists(NotesFilePath))
            {
                try
                {
                    var loaded = SerializationTools.DeserializeFromXml<List<NoteEntry>>(NotesFilePath);
                    if (loaded != null)
                    {
                        _notesCache = loaded
                            .Where(x => !string.IsNullOrEmpty(x.CacheId) && !string.IsNullOrEmpty(x.Note))
                            .ToDictionary(x => x.CacheId, x => x.Note);
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine("Failed to load CustomNotes.xml: " + ex.Message);
                }
            }
        }

        public static string GetNote(string cacheId)
        {
            if (string.IsNullOrEmpty(cacheId)) return string.Empty;
            lock (NotesLock)
                return _notesCache.TryGetValue(cacheId, out var note) ? note : string.Empty;
        }

        public static void SetNote(string cacheId, string note)
        {
            if (string.IsNullOrEmpty(cacheId)) return;

            lock (NotesLock)
            {
                if (string.IsNullOrEmpty(note))
                    _notesCache.Remove(cacheId);
                else
                    _notesCache[cacheId] = note;

                Save();
            }
        }

        private static void Save()
        {
            try
            {
                var listToSave = _notesCache.Select(kv => new NoteEntry { CacheId = kv.Key, Note = kv.Value }).ToList();
                WriteToFile(NotesFilePath, listToSave);
            }
            catch (Exception ex)
            {
                Console.WriteLine("Failed to save CustomNotes.xml: " + ex.Message);
            }
        }

        internal static void WriteToFile(string filename, List<NoteEntry> entries)
        {
            var temporaryFile = filename + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                // Keep the previous file intact if serialization fails.
                SerializationTools.SerializeToXml(temporaryFile, entries);
                File.Move(temporaryFile, filename, true);
            }
            finally
            {
                try { File.Delete(temporaryFile); }
                catch (Exception ex) { Console.WriteLine("Failed to remove temporary notes file: " + ex.Message); }
            }
        }

        public class NoteEntry
        {
            public string CacheId { get; set; }
            public string Note { get; set; }
        }
    }
}
