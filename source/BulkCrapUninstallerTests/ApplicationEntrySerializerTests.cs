using System.IO;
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
