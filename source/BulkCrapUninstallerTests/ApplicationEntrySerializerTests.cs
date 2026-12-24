using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Linq;
using System.Xml.Linq;
using Klocman.Tools;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UninstallTools;

namespace BulkCrapUninstallerTests
{
    [TestClass]
    public sealed class ApplicationEntrySerializerTests
    {
        [TestMethod]
        public void StreamingJsonAndXmlPreserveMetadataWithoutPublishingPrivateFields()
        {
            var app = new ApplicationUninstallerEntry
            {
                DisplayName = "範例 👋", WebsiteText = "https://example.org/AppID",
                InstallDate = new DateTime(2026, 12, 20, 0, 0, 0, DateTimeKind.Utc),
                CustomNote = "personal note", Publisher = "Publisher"
            };
            var entries = Enumerable.Repeat(app, 256);
            var file = Path.GetTempFileName();
            try
            {
                ApplicationEntrySerializer.SerializeApplicationEntriesToJson(file, entries);
                var data = ApplicationEntrySerializer.SerializeApplicationEntriesToJson(entries);
                Assert.AreEqual(data, File.ReadAllText(file));
                using var output = new MemoryStream();
                ApplicationEntrySerializer.WriteJson(output, entries);
                CollectionAssert.AreEqual(File.ReadAllBytes(file), output.ToArray());
                Assert.IsTrue(output.CanWrite);
                using var json = JsonDocument.Parse(data);
                Assert.AreEqual(256, json.RootElement.GetArrayLength());
                var row = json.RootElement[255];
                Assert.AreEqual(app.DisplayName, row.GetProperty("DisplayName").GetString());
                Assert.AreEqual("2026-12-20", row.GetProperty("InstallDate").GetString());
                Assert.AreEqual(JsonValueKind.Null, row.GetProperty("BundleProviderKey").ValueKind);
                Assert.AreEqual(app.WebsiteText, row.GetProperty("AboutUrl").GetString());
                Assert.IsFalse(row.TryGetProperty("CustomNote", out _));
                var xml = ApplicationEntrySerializer.SerializeApplicationEntriesToXml([app]);
                Assert.AreEqual(app.WebsiteText, XDocument.Parse(xml).Descendants("AboutUrl").Single().Value);
                Assert.IsFalse(xml.Contains(app.CustomNote, StringComparison.Ordinal));
            }
            finally { File.Delete(file); }
        }

        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void InterruptedExportDoesNotTruncateThePreviousList(bool json)
        {
            static IEnumerable<ApplicationUninstallerEntry> Broken()
            {
                yield return new ApplicationUninstallerEntry { DisplayName = "uncommitted" };
                throw new IOException("Interrupted");
            }

            var directory = Directory.CreateTempSubdirectory("bcu-export-");
            try
            {
                var file = Path.Combine(directory.FullName, "export");
                File.WriteAllText(file, "previous");
                Assert.Throws<IOException>(() =>
                {
                    if (json) ApplicationEntrySerializer.SerializeApplicationEntriesToJson(file, Broken());
                    else ApplicationEntrySerializer.SerializeApplicationEntries(file, Broken());
                });
                Assert.AreEqual("previous", File.ReadAllText(file));
                Assert.HasCount(1, directory.GetFiles());
            }
            finally { directory.Delete(true); }
        }

        [TestMethod]
        public void SerializeApplicationEntriesInvalidXmlCharactersAreRemovedValidUnicodeIsPreserved()
        {
            var path = Path.GetTempFileName();
            try
            {
                var entry = new ApplicationUninstallerEntry
                {
                    DisplayName = "Test app",
                    Publisher = "\u0001\u0002Pu\u0002blisher",
                    Comment = "Before\u0001after \U0001F600",
                    CacheIdOverride = "Id\u0003value"
                };

                ApplicationEntrySerializer.SerializeApplicationEntries(path, [entry]);

                var result = SerializationTools.DeserializeFromXml<ApplicationEntrySerializer>(path);

                Assert.IsNotNull(result);
                Assert.HasCount(1, result.Items);
                Assert.AreEqual("Publisher", result.Items[0].Publisher);
                Assert.AreEqual("Beforeafter \U0001F600", result.Items[0].Comment);
                Assert.AreEqual("Idvalue", result.Items[0].CacheIdOverride);
                Assert.AreEqual("\u0001\u0002Pu\u0002blisher", entry.Publisher);
                Assert.AreEqual("Before\u0001after \U0001F600", entry.Comment);
                Assert.AreEqual("Id\u0003value", entry.CacheIdOverride);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [TestMethod]
        public void XmlStringExportRemovesUnpairedSurrogatesAndPreservesValidUnicode()
        {
            const string original = "\uDC00Start\uD800 \U0001F600\uFFFD\uDFFF";
            var entry = new ApplicationUninstallerEntry { Comment = original };

            var xml = ApplicationEntrySerializer.SerializeApplicationEntriesToXml([entry]);

            var comment = XDocument.Parse(xml).Descendants(nameof(ApplicationUninstallerEntry.Comment)).Single();
            Assert.AreEqual("Start \U0001F600\uFFFD", comment.Value);
            Assert.AreEqual(original, entry.Comment);
        }

        [TestMethod]
        public void XmlSanitizerHandlesEntirelyValidAndEntirelyInvalidStrings()
        {
            const string valid = "\t\n\r資料\uFFFD\U00010000\U0010FFFF";
            Assert.AreSame(valid, SerializationTools.SanitizeInvalidXmlCharacters(valid));
            Assert.AreEqual(string.Empty, SerializationTools.SanitizeInvalidXmlCharacters("\0\u0001\uFFFE\uFFFF"));
        }
    }
}
