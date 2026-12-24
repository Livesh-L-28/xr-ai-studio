using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace XRAI.Toolkit.Runtime.Validation
{
    public sealed class StructuredExtractionResult
    {
        public bool Succeeded;
        public string ExtractedJson = string.Empty;
        public JObject ParsedObject;
        public string ErrorCode = string.Empty;
        public string ErrorMessage = string.Empty;
    }

    /// <summary>
    /// Shared safe JSON object extractor for structured LLM outputs.
    /// Strips &lt;think&gt;...&lt;/think&gt; blocks and Markdown code fences, supports nested objects,
    /// and strictly rejects malformed, truncated, or multiple ambiguous JSON objects.
    /// </summary>
    public static class StructuredJsonExtractor
    {
        private static readonly Regex ThinkRegex = new Regex(@"(?is)<think>.*?</think>", RegexOptions.Compiled);
        private static readonly Regex FenceRegex = new Regex(@"(?is)```(?:json)?\s*(.*?)\s*```", RegexOptions.Compiled);

        public static StructuredExtractionResult ExtractSingleObject(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return Fail("EMPTY_RESPONSE", "Response text is empty.");

            string cleaned = ThinkRegex.Replace(raw, string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(cleaned))
                return Fail("EMPTY_AFTER_THINK_STRIP", "Response contained only reasoning content with no final answer.");

            // Prefer fenced code block content when present
            var fenceMatch = FenceRegex.Match(cleaned);
            if (fenceMatch.Success)
                cleaned = fenceMatch.Groups[1].Value.Trim();

            var candidates = FindTopLevelJsonObjects(cleaned);
            if (candidates.Count == 0)
                return Fail("NO_JSON_OBJECT", "No complete JSON object found in response.");
            if (candidates.Count > 1)
                return Fail("AMBIGUOUS_MULTIPLE_OBJECTS", $"Found {candidates.Count} top-level JSON objects; refusing ambiguous output.");

            string json = candidates[0];
            try
            {
                var obj = JObject.Parse(json);
                return new StructuredExtractionResult
                {
                    Succeeded = true,
                    ExtractedJson = json,
                    ParsedObject = obj
                };
            }
            catch (Exception ex)
            {
                return Fail("MALFORMED_JSON", ex.Message);
            }
        }

        private static List<string> FindTopLevelJsonObjects(string text)
        {
            var results = new List<string>();
            int depth = 0;
            int start = -1;
            bool inString = false;
            bool escape = false;

            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (inString)
                {
                    if (escape) { escape = false; continue; }
                    if (c == '\\') { escape = true; continue; }
                    if (c == '"') inString = false;
                    continue;
                }

                if (c == '"') { inString = true; continue; }
                if (c == '{')
                {
                    if (depth == 0) start = i;
                    depth++;
                }
                else if (c == '}')
                {
                    if (depth == 0) continue;
                    depth--;
                    if (depth == 0 && start >= 0)
                    {
                        results.Add(text.Substring(start, i - start + 1));
                        start = -1;
                    }
                }
            }
            return results;
        }

        private static StructuredExtractionResult Fail(string code, string message) =>
            new StructuredExtractionResult { Succeeded = false, ErrorCode = code, ErrorMessage = message };
    }
}
