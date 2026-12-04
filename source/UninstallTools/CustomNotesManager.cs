using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Xml.Serialization;
using Klocman.Tools;

namespace UninstallTools
{

    public sealed class CustomNotesManager
    {
        private readonly string _filename;

        public CustomNotesManager(string filename)
        {
            if (string.IsNullOrWhiteSpace(filename)) throw new ArgumentException("A notes filename is required", nameof(filename));
            _filename = Path.GetFullPath(filename);
        }


        public IReadOnlyDictionary<string, string> Load() => ReadNotes();

        internal static void ApplySnapshot(IEnumerable<ApplicationUninstallerEntry> entries,
            IReadOnlyDictionary<string, string> notes)
        {
            foreach (var entry in entries)
            {
                var id = entry.GetCacheId();
                if (id != null && notes.TryGetValue(id, out var note)) entry.CustomNote = note;
            }
        }


#nullable enable annotations
        public IReadOnlyDictionary<string, string> SetNotes(IEnumerable<string?> ids, string? note)
#nullable restore annotations
        {
            if (ids == null) throw new ArgumentNullException(nameof(ids));
            var keys = ids.Where(x => !string.IsNullOrEmpty(x)).Select(x => x!).Distinct(StringComparer.Ordinal).ToArray();
            if (keys.Length == 0) return ReadNotes();

            using (AcquireWriteLock())
            {
                var notes = ReadNotes();
                var changed = false;
                foreach (var key in keys)
                {
                    if (string.IsNullOrEmpty(note))
                        changed |= notes.Remove(key);
                    else if (!notes.TryGetValue(key, out var existing) || existing != note)
                    {
                        notes[key] = note;
                        changed = true;
                    }
                }
                if (changed) Save(notes);
                return notes;
            }
        }



        internal NoteTransferSession BeginTransferSession() => new(this, ReadNotes());

        private IReadOnlyDictionary<string, string> CommitTransfers(IReadOnlyList<NoteTransfer> transfers)
        {
            if (transfers.Count == 0) return ReadNotes();

            using (AcquireWriteLock())
            {
                var notes = ReadNotes();
                var changed = false;
                foreach (var transfer in transfers)
                {
                    if (!notes.TryGetValue(transfer.Source, out var sourceValue) || sourceValue != transfer.SourceValue) continue;
                    var targetExists = notes.TryGetValue(transfer.Target, out var targetValue);
                    if (targetExists != transfer.TargetExisted || targetExists && targetValue != transfer.TargetValue) continue;
                    if (targetExists && targetValue == sourceValue) continue;
                    notes[transfer.Target] = sourceValue;
                    changed = true;
                }
                if (changed) Save(notes);
                return notes;
            }
        }

        private readonly record struct NoteTransfer(string Source, string Target, string SourceValue,
            bool TargetExisted, string TargetValue);

        internal sealed class NoteTransferSession
        {
            private readonly CustomNotesManager _store;
            private readonly Dictionary<string, string> _original;
            private readonly Dictionary<string, string> _working;
            private readonly List<NoteTransfer> _transfers = new();
            private readonly object _sync = new();

            internal NoteTransferSession(CustomNotesManager store, Dictionary<string, string> original)
            {
                _store = store;
                _original = original;
                _working = new Dictionary<string, string>(original, StringComparer.Ordinal);
            }

            internal IReadOnlyDictionary<string, string> InitialSnapshot => _original;

#nullable enable annotations
            internal void Record(string? source, string? target)
#nullable restore annotations
            {
                if (string.IsNullOrEmpty(source) || string.IsNullOrEmpty(target)) return;
                lock (_sync)
                {
                    if (!_working.TryGetValue(source, out var incoming) || string.IsNullOrEmpty(incoming)) return;
                    var existed = _working.TryGetValue(target, out var existing);
                    if (existed && incoming.Length <= existing.Length) return;
                    _transfers.Add(new NoteTransfer(source, target, incoming, existed, existing));
                    _working[target] = incoming;
                }
            }

            internal IReadOnlyDictionary<string, string> Commit()
            {
                NoteTransfer[] transfers;
                lock (_sync)
                    transfers = _transfers.ToArray();
                return _store.CommitTransfers(transfers);
            }
        }

        private Dictionary<string, string> ReadNotes()
        {
            try
            {

                using var stream = new FileStream(_filename, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                var loaded = (List<NoteEntry>)new XmlSerializer(typeof(List<NoteEntry>)).Deserialize(stream);
                return (loaded ?? new List<NoteEntry>())
                    .Where(x => !string.IsNullOrEmpty(x.CacheId) && !string.IsNullOrEmpty(x.Note))
                    .ToDictionary(x => x.CacheId, x => x.Note, StringComparer.Ordinal);
            }
            catch (FileNotFoundException)
            {
                return new Dictionary<string, string>(StringComparer.Ordinal);
            }
            catch (DirectoryNotFoundException)
            {
                return new Dictionary<string, string>(StringComparer.Ordinal);
            }
        }

        private FileStream AcquireWriteLock()
        {
            var elapsed = Stopwatch.StartNew();
            while (true)
            {
                try
                {

                    return new FileStream(_filename + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                }
                catch (IOException) when (elapsed.Elapsed < TimeSpan.FromSeconds(5))
                {
                    Thread.Sleep(25);
                }
            }
        }

        private void Save(Dictionary<string, string> notes)
        {
            var entries = notes.Select(x => new NoteEntry { CacheId = x.Key, Note = x.Value }).ToList();
            WriteToFile(_filename, entries);
        }

        internal static void WriteToFile(string filename, List<NoteEntry> entries)
        {
            var temporaryFile = filename + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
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
