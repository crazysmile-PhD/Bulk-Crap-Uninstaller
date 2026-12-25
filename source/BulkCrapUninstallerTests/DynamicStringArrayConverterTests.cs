using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Text.Json;
using UninstallTools.Factory.Json;

namespace BulkCrapUninstallerTests
{
    [TestClass]
    public sealed class DynamicStringArrayConverterTests
    {
        private static readonly JsonSerializerOptions Options = new()
        {
            Converters = { new DynamicStringArrayConverter() }
        };

        [TestMethod]
        [DataRow("\"foo\"", new string[] { "foo" })]
        [DataRow("[\"a\", \"b\", \"c\"]", new string[] { "a", "b", "c" })]
        [DataRow("[]", new string[0])]
        [DataRow("[\"a\"]", new string[] { "a" })]
        [DataRow("[[\"a\", \"b\"], \"c\"]", new string[] { "a", "c" })]
        [DataRow("[[\"a\", \"b\"], [\"c\", \"d\"]]", new string[] { "a", "c" })]
        [DataRow("[[], \"c\"]", new string[] { "c" })]
        [DataRow("[[], []]", new string[0])]
        [DataRow("[[42, \"a\"], \"c\"]", new string[] { "a", "c" })]
        [DataRow("[[42, true, null]]", new string[0])]
        [DataRow("[null, \"a\"]", new string[] { "a" })]
        [DataRow("[[null, \"a\"]]", new string[] { "a" })]
        [DataRow("[[[\"a\"]]]", new string[] { "a" })]
        [DataRow("[[[[\"a\"]]]]", new string[] { "a" })]
        [DataRow("[[[[]]]]", new string[0])]
        [DataRow("[[[], [\"x\"]], \"y\"]", new string[] { "x", "y" })]
        [DataRow("[\"a\", [\"b\"], [[\"c\"]], \"d\"]", new string[] { "a", "b", "c", "d" })]
        [DataRow("[{\"k\":\"v\"}, \"a\"]", new string[] { "a" })]
        [DataRow("[[{\"k\":\"v\"}, \"a\"]]", new string[] { "a" })]
        [DataRow("[\"\"]", new string[] { "" })]
        [DataRow("[[\"\", \"b\"]]", new string[] { "" })]
        [DataRow("[true, false, \"a\"]", new string[] { "a" })]
        [DataRow("[42, \"a\"]", new string[] { "a" })]
        [DataRow("[\"app.exe\", [\"tool.exe\", \"alias\", \"--args\"]]", new string[] { "app.exe", "tool.exe" })]
        [DataRow("[[{\"x\":1}, \"after\"]]", new string[] { "after" })]
        [DataRow("[[[],  [\"x\"]], \"y\"]", new string[] { "x", "y" })]
        [DataRow("[[\"a\"], [], [\"b\"]]", new string[] { "a", "b" })]
        [DataRow("[[42, [], [\"x\"]], \"y\"]", new string[] { "x", "y" })]
        public void ScoopValuesKeepTheFirstStringPerNestedItem(string json, string[] expected)
        {
            var actual = JsonSerializer.Deserialize<string[]>(json, Options);
            CollectionAssert.AreEqual(expected, actual);
        }

        [TestMethod]
        [DataRow("42")]
        [DataRow("{\"x\":1}")]
        public void NonArrayNonStringRootsAreInvalid(string json) =>
            Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<string[]>(json, Options));

        [TestMethod]
        public void RootNullReturnsNull() => Assert.IsNull(JsonSerializer.Deserialize<string[]>("null", Options));
    }
}
