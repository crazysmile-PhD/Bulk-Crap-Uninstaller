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

        public IReadOnlyDictionary<string, string> Load() => Visible(ReadNotes());

        private static Dictionary<string, string> Visible(Dictionary<string, NoteEntry> notes) =>
            notes.Where(p => p.Value.Note.Length != 0).ToDictionary(p => p.Key, p => p.Value.Note, StringComparer.Ordinal);

        internal static void ApplySnapshot(IEnumerable<ApplicationUninstallerEntry> entries,
            IReadOnlyDictionary<string, string> notes, IReadOnlyDictionary<string, string>? edited = null)
        {
            foreach (var entry in entries)
            {
                var id = entry.GetCacheId();
                if (id != null && edited?.ContainsKey(id) == true && !notes.ContainsKey(id))
                    entry.CustomNote = string.Empty;
                entry.StoredNote = id == null ? null : notes.GetValueOrDefault(id, string.Empty);
            }
        }

        public IReadOnlyDictionary<string, string> SetNotes(IEnumerable<string?> ids, string? note) =>
            WriteNotes(ids, note, null);

        internal IReadOnlyDictionary<string, string> EditNotes(IReadOnlyDictionary<string, string> original, string note,
            IEnumerable<ApplicationUninstallerEntry>? entries = null) =>
            WriteNotes(original.Keys, note, original, entries);

        private IReadOnlyDictionary<string, string> WriteNotes(IEnumerable<string?> ids, string? note,
            IReadOnlyDictionary<string, string>? expected, IEnumerable<ApplicationUninstallerEntry>? entries = null)
        {
            ArgumentNullException.ThrowIfNull(ids);
            var keys = ids.Where(x => !string.IsNullOrEmpty(x)).Select(x => x!).ToHashSet(StringComparer.Ordinal);
            if (keys.Count == 0) return Load();
            var text = NoteEntry.Normalize(note);

            return Update(notes =>
            {
                var changed = false;
                // Either key may have received the first note while the merged row was open.
                // Resolve it under the lock so the usual conflict check sees that edit too.
                if (entries != null)
                {
                    foreach (var row in entries)
                    {
                        if (row.MergedNoteId is not { } alias || row.GetCacheId() is not { } id || !keys.Contains(id))
                            continue;
                        var primary = notes.GetValueOrDefault(id);
                        var fallback = notes.GetValueOrDefault(alias);
                        if (primary != null && fallback != null) continue;
                        var existing = primary ?? fallback ?? new NoteEntry();
                        if (existing.Alias != null) continue;
                        notes[alias] = notes[id] = existing with { CacheId = id, Alias = alias };
                        changed = true;
                    }
                }

                // Several keys can refer to one record. Check the whole selection before changing it.
                if (expected != null)
                {
                    foreach (var key in keys)
                    {
                        var current = notes.GetValueOrDefault(key)?.Note ?? string.Empty;
                        if (current != text && current != NoteEntry.Normalize(expected[key]))
                            throw new IOException("The note changed while editing. Refresh the list before saving.");
                    }
                }

                foreach (var key in keys)
                {
                    var old = notes.GetValueOrDefault(key) ?? new NoteEntry { CacheId = key };
                    // The editor skips untouched drafts. An explicit save also claims a matching import.
                    if (old.Note == text && (expected == null || old.UserEdited)) continue;
                    old.UserEdited |= expected != null || old.Note.Length != 0;
                    old.Note = text;
                    notes[key] = old;
                    changed = true;
                }
                return changed;
            }, CancellationToken.None);
        }

        // Both user edits and scan transfers publish one validated document while holding the same lock.
        private Dictionary<string, string> Update(Func<Dictionary<string, NoteEntry>, bool> change, CancellationToken token)
        {
            using var writeLock = AcquireWriteLock(token);
            token.ThrowIfCancellationRequested();
            var notes = ReadNotes();
            var changed = change(notes);
            token.ThrowIfCancellationRequested();
            if (changed)
                WriteToFile(_filename, notes.Values.Distinct().ToList(), token);
            return Visible(notes);
        }

        internal NoteTransferSession BeginTransferSession() => new(this, ReadNotes());

        internal sealed class NoteTransferSession(CustomNotesManager store, Dictionary<string, NoteEntry> original)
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

            private IReadOnlyDictionary<string, string> Commit(IEnumerable<ApplicationUninstallerEntry> entries, CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                (string Source, string Target)[] merges;
                lock (_sync) merges = _merges.ToArray();
                // A name and location can be shared across registry hives. Only link a
                // fallback ID if a real merge and exactly one final row agree on its owner.
                var owners = new Dictionary<string, ApplicationUninstallerEntry?>(StringComparer.Ordinal);
                foreach (var row in entries)
                {
                    if (merges.Length != 0)
                    {
                        var fallback = row.FallbackId;
                        if (fallback != null && !owners.TryAdd(fallback, row)) owners[fallback] = null;
                        if (row.MergedNoteId is { } alias && alias != fallback && !owners.TryAdd(alias, row))
                            owners[alias] = null;
                    }
                    row.MergedNoteId = null;
                }
                foreach (var (source, target) in merges)
                    if (owners.GetValueOrDefault(source) is { } row && row.GetCacheId() == target)
                        row.MergedNoteId = source;

                if (!merges.Any(p => original.ContainsKey(p.Source) || original.ContainsKey(p.Target))) return store.Load();

                return store.Update(current =>
                {
                    // Replay the same ordered merges against the scan and disk versions. If another
                    // writer changed either endpoint, dependent transfers must not carry stale text.
                    var expected = new Dictionary<string, NoteEntry>(original, StringComparer.Ordinal);
                    var changed = false;
                    foreach (var (source, target) in merges)
                    {
                        var shared = owners.TryGetValue(source, out var owner);
                        if (shared && owner?.GetCacheId() != target) continue;

                        var incoming = expected.GetValueOrDefault(source);
                        var prior = expected.GetValueOrDefault(target);
                        // Never reassign an alias or overwrite an independent user choice.
                        if (incoming?.Alias == source || prior?.Alias == target) continue;
                        shared &= prior?.Alias == null && incoming?.Alias == null;
                        var winner = NoteEntry.Preferred(prior, incoming);
                        if (winner == null || (winner == prior && !shared)) continue;

                        var merged = winner with { CacheId = target, Alias = shared ? source : prior?.Alias };
                        expected[target] = merged;
                        if (merged.Alias != null) expected[merged.Alias] = merged;
                        if (current.GetValueOrDefault(source) != incoming || current.GetValueOrDefault(target) != prior) continue;
                        current[target] = merged;
                        if (merged.Alias != null) current[merged.Alias] = merged;
                        changed = true;
                    }
                    return changed;
                }, cancellationToken);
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

        private Dictionary<string, NoteEntry> ReadNotes()
        {
            var notes = new Dictionary<string, NoteEntry>(StringComparer.Ordinal);
            try
            {
                foreach (var entry in SerializationTools.DeserializeFromXml<List<NoteEntry>>(_filename))
                {
                    if (entry == null) throw new InvalidDataException("The notes document contains a null entry.");
                    if (string.IsNullOrEmpty(entry.CacheId)) continue;
                    if (!entry.UserEdited && entry.Note.Length == 0) continue;
                    notes.Add(entry.CacheId, entry);
                    if (!string.IsNullOrEmpty(entry.Alias)) notes.Add(entry.Alias, entry);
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

    public sealed record NoteEntry
    {
        public string CacheId { get; set; } = string.Empty;
        public string Note
        {
            get;
            set => field = Normalize(value);
        } = string.Empty;

        internal static string Normalize(string? text) =>
            text?.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n') ?? string.Empty;

        internal static NoteEntry? Preferred(NoteEntry? current, NoteEntry? incoming)
        {
            if (current == null) return incoming;
            if (incoming == null) return current;
            if (current.UserEdited && incoming.UserEdited && current.Note != incoming.Note) return null;
            if (current.UserEdited != incoming.UserEdited) return current.UserEdited ? current : incoming;
            return incoming.Note.Length > current.Note.Length ? incoming : current;
        }

        [XmlAttribute]
        public string? Alias { get; init; }

        [XmlAttribute, DefaultValue(false)]
        public bool UserEdited { get; set; }
    }
}
