using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace XRAI.Toolkit.Runtime.Providers
{
    /// <summary>
    /// Request/response contract builders for Gemini, Claude (Anthropic), and Azure OpenAI HTTP APIs.
    /// Zero raw credentials are stored here; callers supply API keys via ICredentialProvider / env vars.
    /// </summary>
    public static class CloudLlmProviderAdapters
    {
        public static string BuildGeminiGenerateUrl(string model, string apiKey)
        {
            if (string.IsNullOrWhiteSpace(model)) throw new ArgumentException("Model is required.");
            if (string.IsNullOrWhiteSpace(apiKey)) throw new ArgumentException("API key is required.");
            return $"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(model.Trim())}:generateContent?key={Uri.EscapeDataString(apiKey.Trim())}";
        }

        public static string BuildGeminiRequestJson(string prompt, string systemPrompt = null, float temperature = 0.2f, int maxOutputTokens = 512)
        {
            var root = new JObject
            {
                ["contents"] = new JArray
                {
                    new JObject
                    {
                        ["role"] = "user",
                        ["parts"] = new JArray { new JObject { ["text"] = prompt ?? string.Empty } }
                    }
                },
                ["generationConfig"] = new JObject
                {
                    ["temperature"] = temperature,
                    ["maxOutputTokens"] = maxOutputTokens
                }
            };
            if (!string.IsNullOrWhiteSpace(systemPrompt))
            {
                root["systemInstruction"] = new JObject
                {
                    ["parts"] = new JArray { new JObject { ["text"] = systemPrompt } }
                };
            }
            return root.ToString(Formatting.None);
        }

        public static string ParseGeminiResponseText(string json)
        {
            var obj = JObject.Parse(json);
            return obj.SelectToken("candidates[0].content.parts[0].text")?.ToString() ?? string.Empty;
        }

        public static string BuildClaudeRequestJson(string model, string prompt, string systemPrompt = null, int maxTokens = 512)
        {
            if (string.IsNullOrWhiteSpace(model)) throw new ArgumentException("Model is required.");
            var root = new JObject
            {
                ["model"] = model.Trim(),
                ["max_tokens"] = maxTokens,
                ["messages"] = new JArray
                {
                    new JObject { ["role"] = "user", ["content"] = prompt ?? string.Empty }
                }
            };
            if (!string.IsNullOrWhiteSpace(systemPrompt))
                root["system"] = systemPrompt;
            return root.ToString(Formatting.None);
        }

        public static string ParseClaudeResponseText(string json)
        {
            var obj = JObject.Parse(json);
            return obj.SelectToken("content[0].text")?.ToString() ?? string.Empty;
        }

        public static string BuildAzureOpenAiChatUrl(string endpoint, string deployment, string apiVersion = "2024-06-01")
        {
            if (string.IsNullOrWhiteSpace(endpoint)) throw new ArgumentException("Azure endpoint is required.");
            if (string.IsNullOrWhiteSpace(deployment)) throw new ArgumentException("Deployment name is required.");
            return $"{endpoint.TrimEnd('/')}/openai/deployments/{Uri.EscapeDataString(deployment.Trim())}/chat/completions?api-version={Uri.EscapeDataString(apiVersion)}";
        }
    }
}
