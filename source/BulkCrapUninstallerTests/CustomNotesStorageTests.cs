using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Klocman.Tools;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;

namespace BulkCrapUninstallerTests
{
    [TestClass]
    public class CustomNotesStorageTests
    {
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
