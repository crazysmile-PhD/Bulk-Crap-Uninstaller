#nullable enable annotations
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using BulkCrapUninstaller.Functions.ApplicationList;
using Klocman.Tools;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;
using UninstallTools.Factory;

namespace BulkCrapUninstallerTests
{
    [TestClass]
    public class CustomNotesStorageTests
    {
        [TestMethod]
        public void EntriesHoldNotesWithoutReadingOrWritingAStore()
        {
            var entry = new ApplicationUninstallerEntry { CacheIdOverride = "before", CustomNote = "my note" };
            entry.CacheIdOverride = "after";
            Assert.AreEqual("my note", entry.CustomNote);
        }

        [TestMethod]
        public void MergeTransfersToTheFinalIdentityAndDefersPersistence()
        {
            var folder = Directory.CreateTempSubdirectory("bcu-notes-");
            var filename = Path.Combine(folder.FullName, "notes.xml");
            try
            {
                var store = new CustomNotesManager(filename);
                var source = new ApplicationUninstallerEntry { DisplayName = "Longer product name", InstallLocation = @"C:\A much longer location", CacheIdOverride = "source" };
                var target = new ApplicationUninstallerEntry { DisplayName = "Short", InstallLocation = @"C:\Old" };
                var sourceId = source.GetCacheId() ?? throw new InvalidOperationException("The fixture requires an ID");
                var intermediateId = source.DisplayName + target.InstallLocation;
                store.SetNotes(new[] { sourceId }, "source note");
                var before = File.ReadAllBytes(filename);
                var transfers = new List<(string? Source, string? Target)>();
                var session = store.BeginTransferSession();

                ApplicationEntryMerger.CopyMissingInformation(target, source, (from, to) =>
                {
                    transfers.Add((from, to));
                    session.Record(from, to);
                });

                CollectionAssert.AreEqual(before, File.ReadAllBytes(filename));
                var finalId = target.GetCacheId() ?? throw new InvalidOperationException("The merged entry requires an ID");
                Assert.AreEqual((sourceId, finalId), transfers.Single());
                Assert.AreNotEqual(intermediateId, finalId);
                var notes = session.Commit();
                Assert.IsFalse(notes.ContainsKey(intermediateId));
                Assert.AreEqual("source note", notes[finalId]);
                Assert.AreEqual("source note", notes[sourceId]);
            }
            finally
            {
                foreach (var file in folder.GetFiles()) file.Delete();
                folder.Delete();
            }
        }

        [TestMethod]
        public void TransfersReplayInOrderAndOnlyReplaceShorterNotes()
        {
            var folder = Directory.CreateTempSubdirectory("bcu-notes-");
            var filename = Path.Combine(folder.FullName, "notes.xml");
            try
            {
                var store = new CustomNotesManager(filename);
                store.SetNotes(new[] { "a" }, "a long note");
                store.SetNotes(new[] { "b" }, "old");
                store.SetNotes(new[] { "d" }, "an even longer note");
                var session = store.BeginTransferSession();
                foreach (var (source, target) in new[] { ("a", "b"), ("b", "c"), ("c", "d"), ("missing", "e"), ("a", (string?)null) })
                    session.Record(source, target);
                var result = session.Commit();
                Assert.AreEqual("a long note", result["b"]);
                Assert.AreEqual("a long note", result["c"]);
                Assert.AreEqual("an even longer note", result["d"]);
                Assert.IsFalse(result.ContainsKey("e"));
            }
            finally
            {
                foreach (var file in folder.GetFiles()) file.Delete();
                folder.Delete();
            }
        }

        [TestMethod]
        public void EqualLengthTransferKeepsExistingNote()
        {
            var folder = Directory.CreateTempSubdirectory("bcu-notes-");
            var filename = Path.Combine(folder.FullName, "notes.xml");
            try
            {
                var store = new CustomNotesManager(filename);
                store.SetNotes(new[] { "source" }, "abcd");
                store.SetNotes(new[] { "target" }, "wxyz");
                var session = store.BeginTransferSession();
                session.Record("source", "target");
                Assert.AreEqual("wxyz", session.Commit()["target"]);
            }
            finally
            {
                foreach (var file in folder.GetFiles()) file.Delete();
                folder.Delete();
            }
        }

        [TestMethod]
        public void ReadsExistingLegacyXmlWithoutChangingIds()
        {
            var folder = Directory.CreateTempSubdirectory("bcu-notes-");
            var filename = Path.Combine(folder.FullName, "notes.xml");
            try
            {
                File.WriteAllText(filename, "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" +
                    "<ArrayOfNoteEntry xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" " +
                    "xmlns:xsd=\"http://www.w3.org/2001/XMLSchema\"><NoteEntry>" +
                    "<CacheId>legacy-id</CacheId><Note>existing note</Note></NoteEntry></ArrayOfNoteEntry>");
                var store = new CustomNotesManager(filename);
                Assert.AreEqual("existing note", store.Load()["legacy-id"]);
                store.SetNotes(new[] { "new-id" }, "new note");
                var loaded = store.Load();
                Assert.AreEqual("existing note", loaded["legacy-id"]);
                Assert.AreEqual("new note", loaded["new-id"]);
            }
            finally
            {
                foreach (var file in folder.GetFiles()) file.Delete();
                folder.Delete();
            }
        }

        [TestMethod]
        public void LaterExternalEditOrDeletionWinsOverPendingTransfer()
        {
            var folder = Directory.CreateTempSubdirectory("bcu-notes-");
            var filename = Path.Combine(folder.FullName, "notes.xml");
            try
            {
                var store = new CustomNotesManager(filename);
                store.SetNotes(new[] { "source" }, "long source note");
                store.SetNotes(new[] { "edited", "deleted" }, "old");
                var session = store.BeginTransferSession();
                session.Record("source", "edited");
                session.Record("source", "deleted");
                session.Record("source", "new");

                var otherProcess = new CustomNotesManager(filename);
                otherProcess.SetNotes(new[] { "edited" }, "new");
                otherProcess.SetNotes(new[] { "deleted" }, null);
                otherProcess.SetNotes(new[] { "unrelated" }, "keep");
                var result = session.Commit();

                Assert.AreEqual("new", result["edited"]);
                Assert.IsFalse(result.ContainsKey("deleted"));
                Assert.AreEqual("long source note", result["new"]);
                Assert.AreEqual("keep", result["unrelated"]);
            }
            finally
            {
                foreach (var file in folder.GetFiles()) file.Delete();
                folder.Delete();
            }
        }

        [TestMethod]
        public void LaterSourceChangeStopsTheDependentTransferChain()
        {
            var folder = Directory.CreateTempSubdirectory("bcu-notes-");
            var filename = Path.Combine(folder.FullName, "notes.xml");
            try
            {
                var store = new CustomNotesManager(filename);
                store.SetNotes(new[] { "a" }, "long source note");
                store.SetNotes(new[] { "b" }, "old");
                var session = store.BeginTransferSession();
                session.Record("a", "b");
                session.Record("b", "c");
                new CustomNotesManager(filename).SetNotes(new[] { "a" }, null);
                var result = session.Commit();
                Assert.IsFalse(result.ContainsKey("a"));
                Assert.AreEqual("old", result["b"]);
                Assert.IsFalse(result.ContainsKey("c"));
            }
            finally
            {
                foreach (var file in folder.GetFiles()) file.Delete();
                folder.Delete();
            }
        }

        [TestMethod]
        public void NoteEditRefreshesAllMatchingEntriesAndKeepsFactoryValues()
        {
            var first = new ApplicationUninstallerEntry { CacheIdOverride = "edited", CustomNote = "old" };
            var duplicate = new ApplicationUninstallerEntry { CacheIdOverride = "edited", CustomNote = "old" };
            var supplied = new ApplicationUninstallerEntry { CacheIdOverride = "supplied", CustomNote = "factory" };
            var entries = new[] { first, duplicate, supplied };
            var edited = new HashSet<string> { "edited" };
            DesktopNoteUpdates.ApplyEditedSnapshot(entries, new Dictionary<string, string> { ["edited"] = "new" }, edited);
            Assert.AreEqual("new", first.CustomNote);
            Assert.AreEqual("new", duplicate.CustomNote);
            Assert.AreEqual("factory", supplied.CustomNote);
            DesktopNoteUpdates.ApplyEditedSnapshot(entries, new Dictionary<string, string>(), edited);
            Assert.AreEqual(string.Empty, first.CustomNote);
            Assert.AreEqual(string.Empty, duplicate.CustomNote);
            Assert.AreEqual("factory", supplied.CustomNote);
        }

        [TestMethod]
        public void CachedEntriesDoNotRestoreStaleNotes()
        {
            var target = new ApplicationUninstallerEntry { CacheIdOverride = "id" };
            var cached = new ApplicationUninstallerEntry { CacheIdOverride = "id", CustomNote = "stale" };
            var path = Path.GetTempFileName();
            try
            {
                var cache = new ApplicationUninstallerFactoryCache(path);
                cache.Save([cached]);
                Assert.IsTrue(cache.TryApply(target));
            }
            finally { File.Delete(path); }
            Assert.AreEqual(string.Empty, target.CustomNote);
        }

        [TestMethod]
        public void StoredNotesWinButFactoryNotesSurviveWhenNoStoredNoteExists()
        {
            var stored = new ApplicationUninstallerEntry { CacheIdOverride = "stored", CustomNote = "factory" };
            var supplied = new ApplicationUninstallerEntry { CacheIdOverride = "supplied", CustomNote = "factory note" };
            CustomNotesManager.ApplySnapshot(new[] { stored, supplied }, new Dictionary<string, string> { ["stored"] = "user note" });
            Assert.AreEqual("user note", stored.CustomNote);
            Assert.AreEqual("factory note", supplied.CustomNote);
        }

        [TestMethod]
        public void ConcurrentStoresPreserveDistinctUpdates()
        {
            var folder = Directory.CreateTempSubdirectory("bcu-notes-");
            var filename = Path.Combine(folder.FullName, "notes.xml");
            try
            {
                Parallel.For(0, 24, index => new CustomNotesManager(filename).SetNotes(new[] { $"id-{index}" }, $"note-{index}"));
                var loaded = new CustomNotesManager(filename).Load();
                Assert.AreEqual(24, loaded.Count);
                for (var i = 0; i < 24; i++) Assert.AreEqual($"note-{i}", loaded[$"id-{i}"]);
            }
            finally
            {
                foreach (var file in folder.GetFiles()) file.Delete();
                folder.Delete();
            }
        }

        [TestMethod]
        public void InvalidExistingNotesAreNotOverwritten()
        {
            var folder = Directory.CreateTempSubdirectory("bcu-notes-");
            var filename = Path.Combine(folder.FullName, "notes.xml");
            try
            {
                File.WriteAllText(filename, "<broken");
                var store = new CustomNotesManager(filename);
                Assert.Throws<InvalidOperationException>(() => store.SetNotes(new[] { "key" }, "note"));
                Assert.AreEqual("<broken", File.ReadAllText(filename));
            }
            finally
            {
                foreach (var file in folder.GetFiles()) file.Delete();
                folder.Delete();
            }
        }

        [TestMethod]
        public void FailedSerializationPreservesThePreviousFile()
        {
            var folder = Directory.CreateTempSubdirectory("bcu-notes-");
            var filename = Path.Combine(folder.FullName, "notes.xml");
            try
            {
                File.WriteAllText(filename, "previous content");
                var invalid = new List<CustomNotesManager.NoteEntry>
                {
                    new() { CacheId = "test", Note = "invalid \u0001 character" }
                };

                Assert.Throws<InvalidOperationException>(() => CustomNotesManager.WriteToFile(filename, invalid));

                Assert.AreEqual("previous content", File.ReadAllText(filename));
                CollectionAssert.AreEqual(new[] { filename }, folder.GetFiles().Select(x => x.FullName).ToArray());
            }
            finally
            {
                foreach (var file in folder.GetFiles()) file.Delete();
                folder.Delete();
            }
        }

        [TestMethod]
        public void SuccessfulSaveKeepsTheExistingXmlFormat()
        {
            var folder = Directory.CreateTempSubdirectory("bcu-notes-");
            var filename = Path.Combine(folder.FullName, "notes.xml");
            try
            {
                var entries = new List<CustomNotesManager.NoteEntry> { new() { CacheId = "test", Note = "example" } };
                File.WriteAllText(filename, "previous content");

                CustomNotesManager.WriteToFile(filename, entries);

                var loaded = SerializationTools.DeserializeFromXml<List<CustomNotesManager.NoteEntry>>(filename);
                Assert.AreEqual("test", loaded.Single().CacheId);
                Assert.AreEqual("example", loaded.Single().Note);
                CollectionAssert.AreEqual(new[] { filename }, folder.GetFiles().Select(x => x.FullName).ToArray());
            }
            finally
            {
                foreach (var file in folder.GetFiles()) file.Delete();
                folder.Delete();
            }
        }
    }
}
