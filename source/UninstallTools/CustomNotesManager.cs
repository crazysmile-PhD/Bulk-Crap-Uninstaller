#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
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

        public IReadOnlyDictionary<string, string> SetNotes(IEnumerable<string?> ids, string? note) =>
            SetNotes(ids, note, userEdit: false);

        internal IReadOnlyDictionary<string, string> SetNotes(IEnumerable<string?> ids, string? note, bool userEdit)
        {
            ArgumentNullException.ThrowIfNull(ids);
            var keys = ids.Where(x => !string.IsNullOrEmpty(x)).Select(x => x!).Distinct(StringComparer.Ordinal).ToArray();
            if (keys.Length == 0) return ReadNotes();

            using (AcquireWriteLock())
            {
                var notes = ReadNotes(out var edits);
                var changed = false;
                foreach (var key in keys)
                {
                    // An explicit batch replacement covers every selected ID, even when
                    // its value already matches or the user cleared an empty target.
                    if (userEdit && keys.Length > 1) changed |= edits.Add(key);
                    if (string.IsNullOrEmpty(note))
                    {
                        if (!notes.Remove(key)) continue;
                        // Remember the clear, but never keep the deleted text.
                        edits.Add(key);
                        changed = true;
                    }
                    else if (!notes.TryGetValue(key, out var existing) || existing != note)
                    {
                        // Fresh factory values still participate in longest-note migration.
                        if (userEdit || existing != null) edits.Add(key);
                        notes[key] = note;
                        changed = true;
                    }
                }
                if (changed) Save(notes, edits);
                return notes;
            }
        }

        internal NoteTransferSession BeginTransferSession() => new(this, ReadNotes(out var edits), edits);

        private Dictionary<string, string> CommitTransfers(IReadOnlyList<NoteTransfer> transfers, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (transfers.Count == 0) return ReadNotes();

            using (AcquireWriteLock(cancellationToken))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var notes = ReadNotes(out var edits);
                var changed = false;
                foreach (var transfer in transfers)
                {
                    // An edit followed by a clear may look identical to a missing target.
                    if (edits.Contains(transfer.Target)) continue;
                    if (!notes.TryGetValue(transfer.Source, out var sourceValue) || sourceValue != transfer.SourceValue) continue;
                    var targetExists = notes.TryGetValue(transfer.Target, out var targetValue);
                    if (targetExists != transfer.TargetExisted || targetExists && targetValue != transfer.TargetValue) continue;
                    if (targetExists && targetValue == sourceValue) continue;
                    notes[transfer.Target] = sourceValue;
                    changed = true;
                }
                cancellationToken.ThrowIfCancellationRequested();
                if (changed) Save(notes, edits, cancellationToken);
                return notes;
            }
        }

        private readonly record struct NoteTransfer(string Source, string Target, string SourceValue,
            bool TargetExisted, string? TargetValue);

        internal sealed class NoteTransferSession
        {
            private readonly CustomNotesManager _store;
            private readonly Dictionary<string, string> _original;
            private readonly Dictionary<string, string> _working;
            private readonly HashSet<string> _edits;
            private readonly List<NoteTransfer> _transfers = new();
            private readonly Lock _sync = new();

            internal NoteTransferSession(CustomNotesManager store, Dictionary<string, string> original, HashSet<string> edits)
            {
                _store = store;
                _original = original;
                _edits = edits;
                _working = new Dictionary<string, string>(original, StringComparer.Ordinal);
            }

            internal IReadOnlyDictionary<string, string> InitialSnapshot => _original;

            internal void Record(string? source, string? target)
            {
                if (string.IsNullOrEmpty(source) || string.IsNullOrEmpty(target)) return;
                lock (_sync)
                {
                    if (_edits.Contains(target)) return;
                    if (!_working.TryGetValue(source, out var incoming) || string.IsNullOrEmpty(incoming)) return;
                    var existed = _working.TryGetValue(target, out var existing);
                    if (existing != null && incoming.Length <= existing.Length) return;
                    _transfers.Add(new NoteTransfer(source, target, incoming, existed, existing));
                    _working[target] = incoming;
                }
            }

            internal IReadOnlyDictionary<string, string> Commit(CancellationToken cancellationToken = default)
            {
                NoteTransfer[] transfers;
                lock (_sync)
                    transfers = _transfers.ToArray();
                return _store.CommitTransfers(transfers, cancellationToken);
            }

            internal void Apply(IEnumerable<ApplicationUninstallerEntry> entries, Action<Exception> reportError,
                CancellationToken cancellationToken)
            {
                IReadOnlyDictionary<string, string> snapshot;
                try
                {
                    snapshot = Commit(cancellationToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    reportError(ex);
                    snapshot = InitialSnapshot;
                }
                ApplySnapshot(entries, snapshot);
            }
        }

        private Dictionary<string, string> ReadNotes() => ReadNotes(out _);

        private Dictionary<string, string> ReadNotes(out HashSet<string> edits)
        {
            edits = new(StringComparer.Ordinal);
            var notes = new Dictionary<string, string>(StringComparer.Ordinal);
            try
            {
                var entries = SerializationTools.DeserializeFromXml<List<NoteEntry>>(_filename);
                if (entries.Exists(static entry => entry == null))
                    throw new InvalidDataException("The notes document contains a null entry.");
                foreach (var entry in entries)
                {
                    if (string.IsNullOrEmpty(entry.CacheId)) continue;
                    if (entry.UserEdited) edits.Add(entry.CacheId);
                    if (!string.IsNullOrEmpty(entry.Note)) notes.Add(entry.CacheId, entry.Note);
                }
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
            return notes;
        }

        private FileStream AcquireWriteLock(CancellationToken cancellationToken = default)
        {
            var elapsed = Stopwatch.StartNew();
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    return new FileStream(_filename + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                }
                catch (IOException) when (elapsed.Elapsed < TimeSpan.FromSeconds(5))
                {
                    if (cancellationToken.CanBeCanceled) cancellationToken.WaitHandle.WaitOne(25);
                    else Thread.Sleep(25);
                }
            }
        }

        private void Save(Dictionary<string, string> notes, HashSet<string> edits, CancellationToken cancellationToken = default)
        {
            var entries = notes.Select(x => new NoteEntry
            {
                CacheId = x.Key, Note = x.Value, UserEdited = edits.Contains(x.Key)
            }).ToList();
            foreach (var key in edits)
                if (!notes.ContainsKey(key)) entries.Add(new NoteEntry { CacheId = key, UserEdited = true });
            WriteToFile(_filename, entries, cancellationToken);
        }

        internal static void WriteToFile(string filename, List<NoteEntry> entries, CancellationToken cancellationToken = default) =>
            SerializationTools.SerializeToXml(filename, entries, cancellationToken);

    }

    public sealed class NoteEntry
    {
        public string CacheId { get; set; } = string.Empty;
        public string Note { get; set; } = string.Empty;

        [XmlAttribute, DefaultValue(false)]
        public bool UserEdited { get; set; }
    }
}
