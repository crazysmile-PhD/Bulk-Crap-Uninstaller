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

        // An empty edited value is a deliberate clear. Keep it with its key, never in a second index.
        internal readonly record struct Note(string? Text, bool Edited);
        public IReadOnlyDictionary<string, string> Load() => Visible(ReadNotes());

        private static Dictionary<string, string> Visible(Dictionary<string, Note> notes) =>
            notes.Where(p => p.Value.Text != null).ToDictionary(p => p.Key, p => p.Value.Text!, StringComparer.Ordinal);

        internal static void ApplySnapshot(IEnumerable<ApplicationUninstallerEntry> entries,
            IReadOnlyDictionary<string, string> notes, IReadOnlyDictionary<string, string>? edited = null)
        {
            foreach (var entry in entries)
            {
                var id = entry.GetCacheId();
                if (id == null) continue;
                if (notes.TryGetValue(id, out var note)) entry.CustomNote = note;
                else if (edited?.ContainsKey(id) == true) entry.CustomNote = string.Empty;
            }
        }

        public IReadOnlyDictionary<string, string> SetNotes(IEnumerable<string?> ids, string? note) =>
            WriteNotes(ids, note, null);

        internal IReadOnlyDictionary<string, string> EditNotes(IReadOnlyDictionary<string, string> original, string note) =>
            WriteNotes(original.Keys, note, original);

        private IReadOnlyDictionary<string, string> WriteNotes(IEnumerable<string?> ids, string? note,
            IReadOnlyDictionary<string, string>? expected)
        {
            ArgumentNullException.ThrowIfNull(ids);
            var keys = ids.Where(x => !string.IsNullOrEmpty(x)).Select(x => x!).ToHashSet(StringComparer.Ordinal);
            if (keys.Count == 0) return Load();
            if (string.IsNullOrEmpty(note)) note = null;

            return Update(notes =>
            {
                var changed = false;
                foreach (var key in keys)
                {
                    var old = notes.GetValueOrDefault(key);
                    if (old != default && expected != null && expected.TryGetValue(key, out var before) &&
                        (old.Text ?? string.Empty) != before && old.Text != note)
                        throw new IOException("The note changed while editing. Refresh the list before saving.");

                    // A batch replacement also protects selected values already equal to the new text.
                    if (old.Text == note && !(expected != null && keys.Count > 1 && !old.Edited)) continue;
                    notes[key] = new Note(note, expected != null || old.Edited || old.Text != null);
                    changed = true;
                }
                return changed;
            }, CancellationToken.None);
        }

        // Both user edits and scan transfers publish one validated document while holding the same lock.
        private Dictionary<string, string> Update(Func<Dictionary<string, Note>, bool> change, CancellationToken token)
        {
            using var writeLock = AcquireWriteLock(token);
            token.ThrowIfCancellationRequested();
            var notes = ReadNotes();
            var changed = change(notes);
            token.ThrowIfCancellationRequested();
            if (changed)
                WriteToFile(_filename, notes.Select(p => new NoteEntry
                {
                    CacheId = p.Key, Note = p.Value.Text ?? string.Empty, UserEdited = p.Value.Edited
                }).ToList(), token);
            return Visible(notes);
        }

        internal NoteTransferSession BeginTransferSession() => new(this, ReadNotes());

        internal sealed class NoteTransferSession(CustomNotesManager store, Dictionary<string, Note> original)
        {
            private readonly Lock _sync = new();
            private readonly List<(string Source, string Target)> _merges = [];

            internal void Record(string? source, string? target)
            {
                if (string.IsNullOrEmpty(source) || string.IsNullOrEmpty(target) || source == target) return;
                lock (_sync) _merges.Add((source, target));
            }

            internal IReadOnlyDictionary<string, string> Commit(CancellationToken cancellationToken = default) =>
                Commit([], cancellationToken);

            private IReadOnlyDictionary<string, string> Commit(IEnumerable<ApplicationUninstallerEntry> entries,
                CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                // Older XML used the leaf name across all registry hives. Only copy an unambiguous
                // legacy value into an absent destination. Retain the original for older readers.
                var merges = new List<(string Source, string Target)>();
                foreach (var group in entries.Where(e => !string.IsNullOrEmpty(e.RegistryPath) &&
                             string.IsNullOrEmpty(e.CacheIdOverride) && e.RatingId != null && original.ContainsKey(e.RatingId))
                         .GroupBy(e => e.RatingId!, StringComparer.Ordinal))
                {
                    var targets = group.Select(e => e.GetCacheId()!).Distinct(StringComparer.Ordinal).Take(2).ToArray();
                    if (targets.Length == 1 && !original.ContainsKey(targets[0])) merges.Add((group.Key, targets[0]));
                }
                lock (_sync) merges.AddRange(_merges);
                if (!merges.Any(p => original.ContainsKey(p.Source))) return store.Load();

                return store.Update(current =>
                {
                    // Replay the same ordered merges against the scan and disk versions. If another
                    // writer changed either endpoint, dependent transfers must not carry stale text.
                    var expected = new Dictionary<string, Note>(original, StringComparer.Ordinal);
                    var changed = false;
                    foreach (var (source, target) in merges)
                    {
                        if (!expected.TryGetValue(source, out var incoming)) continue;
                        var prior = expected.GetValueOrDefault(target);
                        if (prior.Edited || (prior.Text != null && (incoming.Text?.Length ?? 0) <= prior.Text.Length)) continue;
                        expected[target] = incoming;
                        if (current.GetValueOrDefault(source) != incoming || current.GetValueOrDefault(target) != prior) continue;
                        current[target] = incoming;
                        changed = true;
                    }
                    return changed;
                }, token);
            }

            internal void Apply(IEnumerable<ApplicationUninstallerEntry> entries, Action<Exception> reportError,
                CancellationToken cancellationToken)
            {
                IReadOnlyDictionary<string, string> snapshot;
                try { snapshot = Commit(entries, cancellationToken); }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    reportError(ex);
                    snapshot = Visible(original);
                }
                ApplySnapshot(entries, snapshot);
            }
        }

        private Dictionary<string, Note> ReadNotes()
        {
            var notes = new Dictionary<string, Note>(StringComparer.Ordinal);
            try
            {
                foreach (var entry in SerializationTools.DeserializeFromXml<List<NoteEntry>>(_filename))
                {
                    if (entry == null) throw new InvalidDataException("The notes document contains a null entry.");
                    if (string.IsNullOrEmpty(entry.CacheId)) continue;
                    var text = string.IsNullOrEmpty(entry.Note) ? null : entry.Note;
                    if (entry.UserEdited || text != null) notes.Add(entry.CacheId, new Note(text, entry.UserEdited));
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
