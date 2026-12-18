using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using XRAI.Toolkit.Runtime.Actions;
using XRAI.Toolkit.Runtime.Evaluation;

namespace XRAI.Toolkit.Runtime.Validation
{
    public enum SchemaFieldType
    {
        String,
        Integer,
        Number,
        Boolean,
        Array,
        Object
    }

    [Serializable]
    public sealed class SchemaFieldRule
    {
        public string fieldName = string.Empty;
        public SchemaFieldType fieldType = SchemaFieldType.String;
        public bool required = false;
        public List<string> enumValues = new List<string>();
        public bool hasMin;
        public double minValue;
        public bool hasMax;
        public double maxValue;
        public int minLength = 0;
        public int maxLength = 0;
        public string regexPattern = string.Empty;
    }

    /// <summary>
    /// Reusable JSON Schema subset asset supporting typed fields, required, enum,
    /// min/max, length, regex pattern, and strict unknown-field rejection.
    /// </summary>
    [CreateAssetMenu(fileName = "StructuredSchema", menuName = "XR AI Toolkit/Profiles/Structured Schema")]
    public sealed class StructuredSchemaAsset : ScriptableObject
    {
        public string schemaName = "DefaultSchema";
        public bool strictUnknownFields = true;
        public List<SchemaFieldRule> fields = new List<SchemaFieldRule>();

        public string ExportJsonSchema()
        {
            var props = new JObject();
            var req = new JArray();
            foreach (SchemaFieldRule f in fields)
            {
                if (f == null || string.IsNullOrWhiteSpace(f.fieldName)) continue;
                var p = new JObject { ["type"] = f.fieldType.ToString().ToLowerInvariant() };
                if (f.enumValues != null && f.enumValues.Count > 0) p["enum"] = new JArray(f.enumValues);
                if (f.hasMin) p["minimum"] = f.minValue;
                if (f.hasMax) p["maximum"] = f.maxValue;
                if (f.minLength > 0) p["minLength"] = f.minLength;
                if (f.maxLength > 0) p["maxLength"] = f.maxLength;
                if (!string.IsNullOrWhiteSpace(f.regexPattern)) p["pattern"] = f.regexPattern;
                props[f.fieldName] = p;
                if (f.required) req.Add(f.fieldName);
            }
            var root = new JObject
            {
                ["$schema"] = "https://json-schema.org/draft/2020-12/schema",
                ["title"] = schemaName,
                ["type"] = "object",
                ["additionalProperties"] = !strictUnknownFields,
                ["properties"] = props,
                ["required"] = req
            };
            return root.ToString(Formatting.Indented);
        }
    }

    public sealed class SchemaValidationReport
    {
        public bool IsValid => Errors.Count == 0;
        public JObject ParsedObject;
        public List<string> Errors { get; } = new List<string>();
    }

    public static class SchemaValidatorEngine
    {
        public static SchemaValidationReport ValidateAgainstSchema(string rawJson, StructuredSchemaAsset schema)
        {
            var report = new SchemaValidationReport();
            if (string.IsNullOrWhiteSpace(rawJson))
            {
                report.Errors.Add("Input JSON is empty.");
                return report;
            }

            JObject obj;
            try
            {
                obj = JObject.Parse(ExtractJsonObject(rawJson));
                report.ParsedObject = obj;
            }
            catch (JsonException ex)
            {
                report.Errors.Add($"Malformed JSON: {ex.Message}");
                return report;
            }

            if (schema == null) return report;

            var allowed = new HashSet<string>(StringComparer.Ordinal);
            foreach (SchemaFieldRule rule in schema.fields)
            {
                if (rule == null || string.IsNullOrWhiteSpace(rule.fieldName)) continue;
                allowed.Add(rule.fieldName);

                bool present = obj.TryGetValue(rule.fieldName, StringComparison.Ordinal, out JToken token) && token.Type != JTokenType.Null;
                if (rule.required && !present)
                {
                    report.Errors.Add($"Missing required field '{rule.fieldName}'.");
                    continue;
                }
                if (!present) continue;

                if (!CheckType(token, rule.fieldType))
                {
                    report.Errors.Add($"Field '{rule.fieldName}' expected type '{rule.fieldType}', got '{token.Type}'.");
                    continue;
                }

                if (rule.enumValues != null && rule.enumValues.Count > 0)
                {
                    string strVal = token.ToString();
                    if (!rule.enumValues.Contains(strVal))
                    {
                        report.Errors.Add($"Field '{rule.fieldName}' value '{strVal}' is not in allowed enum [{string.Join(", ", rule.enumValues)}].");
                    }
                }

                if ((rule.fieldType == SchemaFieldType.Integer || rule.fieldType == SchemaFieldType.Number) &&
                    double.TryParse(token.ToString(), out double num))
                {
                    if (rule.hasMin && num < rule.minValue)
                        report.Errors.Add($"Field '{rule.fieldName}' ({num}) < minimum ({rule.minValue}).");
                    if (rule.hasMax && num > rule.maxValue)
                        report.Errors.Add($"Field '{rule.fieldName}' ({num}) > maximum ({rule.maxValue}).");
                }

                if (rule.fieldType == SchemaFieldType.String)
                {
                    string s = token.ToString();
                    if (rule.minLength > 0 && s.Length < rule.minLength)
                        report.Errors.Add($"Field '{rule.fieldName}' length {s.Length} < minLength {rule.minLength}.");
                    if (rule.maxLength > 0 && s.Length > rule.maxLength)
                        report.Errors.Add($"Field '{rule.fieldName}' length {s.Length} > maxLength {rule.maxLength}.");
                    if (!string.IsNullOrWhiteSpace(rule.regexPattern) && !Regex.IsMatch(s, rule.regexPattern))
                        report.Errors.Add($"Field '{rule.fieldName}' does not match pattern '{rule.regexPattern}'.");
                }
            }

            if (schema.strictUnknownFields)
            {
                foreach (JProperty prop in obj.Properties())
                {
                    if (!allowed.Contains(prop.Name))
                    {
                        report.Errors.Add($"Unknown field '{prop.Name}' rejected by strict schema.");
                    }
                }
            }

            return report;
        }

        private static string ExtractJsonObject(string raw)
        {
            string s = raw.Trim();
            int start = s.IndexOf('{');
            int end = s.LastIndexOf('}');
            return (start >= 0 && end > start) ? s.Substring(start, end - start + 1) : s;
        }

        private static bool CheckType(JToken token, SchemaFieldType expected)
        {
            switch (expected)
            {
                case SchemaFieldType.String: return token.Type == JTokenType.String;
                case SchemaFieldType.Integer: return token.Type == JTokenType.Integer;
                case SchemaFieldType.Number: return token.Type == JTokenType.Float || token.Type == JTokenType.Integer;
                case SchemaFieldType.Boolean: return token.Type == JTokenType.Boolean;
                case SchemaFieldType.Array: return token.Type == JTokenType.Array;
                case SchemaFieldType.Object: return token.Type == JTokenType.Object;
                default: return true;
            }
        }
    }
}
