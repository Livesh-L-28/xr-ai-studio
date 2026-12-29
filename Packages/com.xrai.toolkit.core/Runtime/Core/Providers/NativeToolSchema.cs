using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace XRAI.Toolkit.Runtime.Providers
{
    /// <summary>
    /// Fail-closed validation of the documented native-tool JSON Schema subset. Unsupported schema
    /// keywords are rejected during configuration instead of silently weakening argument validation.
    /// Handlers remain responsible for semantic validation and authorization of their operations.
    /// </summary>
    internal static class NativeToolSchema
    {
        private static readonly HashSet<string> Keywords = new HashSet<string>(StringComparer.Ordinal)
        { "type", "description", "title", "properties", "required", "additionalProperties", "enum", "items",
          "minimum", "maximum", "minLength", "maxLength", "minItems", "maxItems" };
        private static readonly HashSet<string> Types = new HashSet<string>(StringComparer.Ordinal)
        { "string", "object", "array", "integer", "number", "boolean", "null" };

        public static void ValidateDefinition(JObject schema)
        {
            if (schema?["type"]?.ToString() != "object") throw new ArgumentException("The root schema must describe an object.");
            ValidateSchema(schema, 0);
        }

        private static void ValidateSchema(JObject schema, int depth)
        {
            if (schema == null || depth > 16 || schema["type"]?.Type != JTokenType.String || !Types.Contains(schema["type"].Value<string>()))
                throw new ArgumentException("Every schema requires one supported type; nesting may not exceed 16 levels.");
            foreach (var property in schema.Properties())
                if (!Keywords.Contains(property.Name)) throw new ArgumentException("Unsupported tool schema keyword.");
            foreach (string constraint in new[] { "minimum", "maximum", "minLength", "maxLength", "minItems", "maxItems" })
                if (schema[constraint] != null && schema[constraint].Type != JTokenType.Integer && schema[constraint].Type != JTokenType.Float)
                    throw new ArgumentException("Schema bounds must be numeric.");
            foreach (string constraint in new[] { "minLength", "maxLength", "minItems", "maxItems" })
                if (schema[constraint] != null && (schema[constraint].Type != JTokenType.Integer || schema[constraint].Value<long>() < 0))
                    throw new ArgumentException("Length bounds must be nonnegative integers.");
            if (schema["enum"] != null && (!(schema["enum"] is JArray values) || values.Count == 0))
                throw new ArgumentException("Schema enum must be a nonempty array.");
            string type = schema["type"].Value<string>();
            if (type == "object")
            {
                if (schema["additionalProperties"] != null && schema["additionalProperties"].Type != JTokenType.Boolean)
                    throw new ArgumentException("Only boolean additionalProperties is supported.");
                if (schema["properties"] != null && !(schema["properties"] is JObject)) throw new ArgumentException("properties must be an object.");
                var properties = schema["properties"] as JObject;
                if (properties != null) foreach (var property in properties.Properties()) ValidateSchema(property.Value as JObject, depth + 1);
                if (schema["required"] != null)
                {
                    if (!(schema["required"] is JArray required) || required.Any(item => item.Type != JTokenType.String || properties?[item.Value<string>()] == null))
                        throw new ArgumentException("required must name declared properties.");
                }
            }
            else if (type == "array") ValidateSchema(schema["items"] as JObject, depth + 1);
        }

        public static void ValidateArguments(JToken value, JObject schema) => ValidateValue(value, schema, 0);

        private static void ValidateValue(JToken value, JObject schema, int depth)
        {
            if (value == null || depth > 16) throw new JsonException("Invalid tool arguments.");
            string type = schema["type"].Value<string>();
            bool valid = type == "string" ? value.Type == JTokenType.String
                : type == "object" ? value.Type == JTokenType.Object
                : type == "array" ? value.Type == JTokenType.Array
                : type == "integer" ? value.Type == JTokenType.Integer
                : type == "number" ? value.Type == JTokenType.Integer || value.Type == JTokenType.Float
                : type == "boolean" ? value.Type == JTokenType.Boolean : value.Type == JTokenType.Null;
            if (!valid) throw new JsonException("Tool argument type mismatch.");
            if (schema["enum"] is JArray choices && !choices.Any(choice => JToken.DeepEquals(choice, value)))
                throw new JsonException("Tool argument not in enum.");
            if (value is JObject obj)
            {
                var properties = schema["properties"] as JObject;
                if (schema["required"] is JArray required)
                    foreach (var name in required) if (obj[name.Value<string>()] == null) throw new JsonException("Missing required tool argument.");
                foreach (var property in obj.Properties())
                {
                    if (properties?[property.Name] is JObject child) ValidateValue(property.Value, child, depth + 1);
                    else if (schema["additionalProperties"]?.Value<bool>() != true)
                        throw new JsonException("Unknown tool argument (default is no additional properties).");
                }
            }
            else if (value is JArray items)
            {
                CheckBounds(items.Count, schema, "minItems", "maxItems");
                foreach (var item in items) ValidateValue(item, (JObject)schema["items"], depth + 1);
            }
            else if (value.Type == JTokenType.String) CheckBounds(value.Value<string>().Length, schema, "minLength", "maxLength");
            else if (value.Type == JTokenType.Float || value.Type == JTokenType.Integer)
            {
                double number = value.Value<double>();
                if (double.IsNaN(number) || double.IsInfinity(number)) throw new JsonException("Nonfinite tool argument.");
                CheckBounds(number, schema, "minimum", "maximum");
            }
        }

        private static void CheckBounds(double value, JObject schema, string minimum, string maximum)
        {
            if ((schema[minimum] != null && value < schema[minimum].Value<double>()) ||
                (schema[maximum] != null && value > schema[maximum].Value<double>())) throw new JsonException("Tool argument outside configured bounds.");
        }
    }
}
