using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace XRAI.Toolkit.Runtime.Providers
{
    [Serializable]
    public sealed class FunctionCallDefinition
    {
        public string Name = string.Empty;
        public string Description = string.Empty;
        public string ParametersJsonSchema = "{\"type\":\"object\",\"properties\":{}}";
    }

    [Serializable]
    public sealed class FunctionCallInvocation
    {
        public string CallId = string.Empty;
        public string Name = string.Empty;
        public Dictionary<string, string> Arguments = new Dictionary<string, string>(StringComparer.Ordinal);
    }

    /// <summary>
    /// Provider-agnostic native function/tool-calling schema builder and parser (A08).
    /// </summary>
    public static class FunctionCallingContracts
    {
        public static string BuildOpenAiToolsJson(IReadOnlyList<FunctionCallDefinition> defs)
        {
            var arr = new JArray();
            if (defs != null)
            {
                foreach (var d in defs)
                {
                    if (d == null || string.IsNullOrWhiteSpace(d.Name)) continue;
                    arr.Add(new JObject
                    {
                        ["type"] = "function",
                        ["function"] = new JObject
                        {
                            ["name"] = d.Name,
                            ["description"] = d.Description ?? string.Empty,
                            ["parameters"] = JObject.Parse(string.IsNullOrWhiteSpace(d.ParametersJsonSchema) ? "{}" : d.ParametersJsonSchema)
                        }
                    });
                }
            }
            return arr.ToString(Formatting.None);
        }

        public static IReadOnlyList<FunctionCallInvocation> ParseOpenAiToolCalls(string responseJson)
        {
            var list = new List<FunctionCallInvocation>();
            if (string.IsNullOrWhiteSpace(responseJson)) return list;
            var root = JObject.Parse(responseJson);
            if (root.SelectToken("choices[0].message.tool_calls") is JArray calls)
            {
                foreach (var c in calls)
                {
                    var inv = new FunctionCallInvocation
                    {
                        CallId = c["id"]?.ToString() ?? string.Empty,
                        Name = c.SelectToken("function.name")?.ToString() ?? string.Empty
                    };
                    string argsRaw = c.SelectToken("function.arguments")?.ToString();
                    if (!string.IsNullOrWhiteSpace(argsRaw))
                    {
                        var argsObj = JObject.Parse(argsRaw);
                        foreach (var prop in argsObj.Properties())
                            inv.Arguments[prop.Name] = prop.Value?.ToString() ?? string.Empty;
                    }
                    list.Add(inv);
                }
            }
            return list;
        }
    }
}
