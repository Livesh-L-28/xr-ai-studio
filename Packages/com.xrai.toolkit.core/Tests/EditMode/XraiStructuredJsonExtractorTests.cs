using NUnit.Framework;
using XRAI.Toolkit.Runtime.Validation;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiStructuredJsonExtractorTests
    {
        [Test]
        public void ExtractsValidJsonAndNestedObjects()
        {
            var r = StructuredJsonExtractor.ExtractSingleObject("{\"action\":\"highlight\",\"meta\":{\"target\":\"valve_1\"}}");
            Assert.IsTrue(r.Succeeded);
            Assert.AreEqual("highlight", r.ParsedObject["action"]?.ToString());
            Assert.AreEqual("valve_1", r.ParsedObject.SelectToken("meta.target")?.ToString());
        }

        [Test]
        public void StripsThinkTagsLeadingProseAndMarkdownFences()
        {
            string raw = "<think>reasoning here</think>\nHere is the JSON:\n```json\n{\"ok\":true}\n```";
            var r = StructuredJsonExtractor.ExtractSingleObject(raw);
            Assert.IsTrue(r.Succeeded);
            Assert.AreEqual(true, r.ParsedObject["ok"]?.ToObject<bool>());
        }

        [Test]
        public void RejectsAmbiguousMultipleObjectsAndMalformedAndTruncatedJson()
        {
            var multi = StructuredJsonExtractor.ExtractSingleObject("{\"a\":1} {\"b\":2}");
            Assert.IsFalse(multi.Succeeded);
            Assert.AreEqual("AMBIGUOUS_MULTIPLE_OBJECTS", multi.ErrorCode);

            var truncated = StructuredJsonExtractor.ExtractSingleObject("{\"a\":1");
            Assert.IsFalse(truncated.Succeeded);
            Assert.AreEqual("NO_JSON_OBJECT", truncated.ErrorCode);

            var bad = StructuredJsonExtractor.ExtractSingleObject("{a: }");
            Assert.IsFalse(bad.Succeeded);
            Assert.AreEqual("MALFORMED_JSON", bad.ErrorCode);

            var onlyThink = StructuredJsonExtractor.ExtractSingleObject("<think>still thinking</think>");
            Assert.IsFalse(onlyThink.Succeeded);
            Assert.AreEqual("EMPTY_AFTER_THINK_STRIP", onlyThink.ErrorCode);
        }
    }
}
