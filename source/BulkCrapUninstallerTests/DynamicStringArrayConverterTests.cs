using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Text.Json;
using UninstallTools.Factory.Json;

namespace BulkCrapUninstallerTests
{
    [TestClass]
    public class DynamicStringArrayConverterTests
    {
        private static readonly JsonSerializerOptions Options = new()
        {
            Converters = { new DynamicStringArrayConverter() }
        };

        private static string[] Deserialize(string json)
        {
            return JsonSerializer.Deserialize<string[]>(json, Options);
        }



        [TestMethod]
        public void BareString_ReturnsSingleElementArray()
        {
            var result = Deserialize("\"foo\"");
            CollectionAssert.AreEqual(new[] { "foo" }, result);
        }



        [TestMethod]
        public void FlatArray_ReturnsAllStrings()
        {
            var result = Deserialize("[\"a\", \"b\", \"c\"]");
            CollectionAssert.AreEqual(new[] { "a", "b", "c" }, result);
        }

        [TestMethod]
        public void EmptyArray_ReturnsEmpty()
        {
            var result = Deserialize("[]");
            CollectionAssert.AreEqual(Array.Empty<string>(), result);
        }

        [TestMethod]
        public void SingleElementArray_ReturnsSingleElement()
        {
            var result = Deserialize("[\"a\"]");
            CollectionAssert.AreEqual(new[] { "a" }, result);
        }



        [TestMethod]
        public void NestedArray_TakesFirstStringOnly()
        {
            var result = Deserialize("[[\"a\", \"b\"], \"c\"]");
            CollectionAssert.AreEqual(new[] { "a", "c" }, result);
        }

        [TestMethod]
        public void MultipleNestedArrays_TakesFirstFromEach()
        {
            var result = Deserialize("[[\"a\", \"b\"], [\"c\", \"d\"]]");
            CollectionAssert.AreEqual(new[] { "a", "c" }, result);
        }

        [TestMethod]
        public void EmptyNestedArray_IsSkipped()
        {
            var result = Deserialize("[[], \"c\"]");
            CollectionAssert.AreEqual(new[] { "c" }, result);
        }

        [TestMethod]
        public void AllEmptyNestedArrays_ReturnsEmpty()
        {
            var result = Deserialize("[[], []]");
            CollectionAssert.AreEqual(Array.Empty<string>(), result);
        }



        [TestMethod]
        public void NonStringFirstInNested_SkipsToFirstString()
        {
            var result = Deserialize("[[42, \"a\"], \"c\"]");
            CollectionAssert.AreEqual(new[] { "a", "c" }, result);
        }

        [TestMethod]
        public void NestedWithOnlyNonStrings_IsSkipped()
        {
            var result = Deserialize("[[42, true, null]]");
            CollectionAssert.AreEqual(Array.Empty<string>(), result);
        }

        [TestMethod]
        public void NullAtTopLevel_IsSkipped()
        {
            var result = Deserialize("[null, \"a\"]");
            CollectionAssert.AreEqual(new[] { "a" }, result);
        }

        [TestMethod]
        public void NullInNestedArray_SkipsToFirstString()
        {
            var result = Deserialize("[[null, \"a\"]]");
            CollectionAssert.AreEqual(new[] { "a" }, result);
        }



        [TestMethod]
        public void TwoDeepNesting_RecursivelyUnwraps()
        {
            var result = Deserialize("[[[\"a\"]]]");
            CollectionAssert.AreEqual(new[] { "a" }, result);
        }

        [TestMethod]
        public void ThreeDeepNesting_RecursivelyUnwraps()
        {
            var result = Deserialize("[[[[\"a\"]]]]");
            CollectionAssert.AreEqual(new[] { "a" }, result);
        }

        [TestMethod]
        public void DeeplyNestedEmpty_ReturnsEmpty()
        {
            var result = Deserialize("[[[[]]]]");
            CollectionAssert.AreEqual(Array.Empty<string>(), result);
        }

        [TestMethod]
        public void EmptyThenNonEmptyInNested_FindsString()
        {
            var result = Deserialize("[[[], [\"x\"]], \"y\"]");
            CollectionAssert.AreEqual(new[] { "x", "y" }, result);
        }



        [TestMethod]
        public void MixedFlatAndNested_CollectsAll()
        {
            var result = Deserialize("[\"a\", [\"b\"], [[\"c\"]], \"d\"]");
            CollectionAssert.AreEqual(new[] { "a", "b", "c", "d" }, result);
        }



        [TestMethod]
        public void ObjectAtTopLevel_IsSkipped()
        {
            var result = Deserialize("[{\"k\":\"v\"}, \"a\"]");
            CollectionAssert.AreEqual(new[] { "a" }, result);
        }

        [TestMethod]
        public void ObjectInNestedArray_IsSkipped()
        {
            var result = Deserialize("[[{\"k\":\"v\"}, \"a\"]]");
            CollectionAssert.AreEqual(new[] { "a" }, result);
        }



        [TestMethod]
        public void InvalidRootToken_ThrowsJsonException()
        {
            Assert.Throws<JsonException>(() => Deserialize("42"));
        }

        [TestMethod]
        public void RootObject_ThrowsJsonException()
        {
            Assert.Throws<JsonException>(() => Deserialize("{\"x\":1}"));
        }

        [TestMethod]
        public void RootNull_ReturnsNull()
        {
            var result = Deserialize("null");
            Assert.IsNull(result);
        }



        [TestMethod]
        public void EmptyStringPreserved_TopLevel()
        {
            var result = Deserialize("[\"\"]");
            CollectionAssert.AreEqual(new[] { "" }, result);
        }

        [TestMethod]
        public void EmptyStringPreserved_InNested()
        {
            var result = Deserialize("[[\"\", \"b\"]]");
            CollectionAssert.AreEqual(new[] { "" }, result);
        }

        [TestMethod]
        public void BooleanAtTopLevel_IsSkipped()
        {
            var result = Deserialize("[true, false, \"a\"]");
            CollectionAssert.AreEqual(new[] { "a" }, result);
        }

        [TestMethod]
        public void NumberAtTopLevel_IsSkipped()
        {
            var result = Deserialize("[42, \"a\"]");
            CollectionAssert.AreEqual(new[] { "a" }, result);
        }

        [TestMethod]
        public void ScoopRealisticBinFormat()
        {

            var result = Deserialize("[\"app.exe\", [\"tool.exe\", \"alias\", \"--args\"]]");
            CollectionAssert.AreEqual(new[] { "app.exe", "tool.exe" }, result);
        }

        [TestMethod]
        public void NestedObjectFollowedByString()
        {
            var result = Deserialize("[[{\"x\":1}, \"after\"]]");
            CollectionAssert.AreEqual(new[] { "after" }, result);
        }

        [TestMethod]
        public void RecursiveNullThenNestedString()
        {

            var result = Deserialize("[[[],  [\"x\"]], \"y\"]");
            CollectionAssert.AreEqual(new[] { "x", "y" }, result);
        }

        [TestMethod]
        public void AdjacentNestedWithEmptyBetween()
        {
            var result = Deserialize("[[\"a\"], [], [\"b\"]]");
            CollectionAssert.AreEqual(new[] { "a", "b" }, result);
        }

        [TestMethod]
        public void NestedWithNonStringsThenDeeperString()
        {

            var result = Deserialize("[[42, [], [\"x\"]], \"y\"]");
            CollectionAssert.AreEqual(new[] { "x", "y" }, result);
        }
    }
}
