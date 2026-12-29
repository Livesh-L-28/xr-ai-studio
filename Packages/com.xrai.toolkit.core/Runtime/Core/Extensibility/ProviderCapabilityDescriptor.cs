using System;
using System.Collections.Generic;

namespace XRAI.Toolkit.Runtime.Extensibility
{
    public enum XraiProviderCategory
    {
        Llm,
        Embedding,
        Knowledge,
        SpeechToText,
        TextToSpeech,
        Vision,
        ToolOrMcp
    }

    /// <summary>
    /// Describes the verified capabilities and external requirements of a registered provider
    /// without assuming every provider supports every feature.
    /// </summary>
    [Serializable]
    public sealed class ProviderCapabilityDescriptor
    {
        public string ProviderId = string.Empty;
        public string DisplayName = string.Empty;
        public XraiProviderCategory Category = XraiProviderCategory.Llm;
        public bool IsLocal;
        public bool RequiresApiKey;
        public string ApiKeyEnvVarName = string.Empty;
        public bool SupportsStreaming;
        public bool SupportsStructuredOutput;
        public bool SupportsJsonSchema;
        public bool SupportsToolCalling;
        public bool SupportsVision;
        public bool SupportsEmbeddings;
        public bool SupportsModelDiscovery;
        public bool SupportsReasoningControls;
        public bool SupportsPromptCaching;
        public int DefaultContextWindowTokens = 4096;
        public string Version = "1.0.0";
        public string DocumentationNote = string.Empty;
        public List<string> OptionalDependencies = new List<string>();
    }

    /// <summary>
    /// Thread-safe catalog of provider capability descriptors for discovery,
    /// Quick Builder readiness checks, and workflow validation.
    /// </summary>
    public static class XraiCapabilityCatalog
    {
        private static readonly object SyncLock = new object();
        private static readonly Dictionary<string, ProviderCapabilityDescriptor> Descriptors =
            new Dictionary<string, ProviderCapabilityDescriptor>(StringComparer.OrdinalIgnoreCase);

        static XraiCapabilityCatalog()
        {
            RegisterDefaults();
        }

        public static void Register(ProviderCapabilityDescriptor descriptor)
        {
            if (descriptor == null || string.IsNullOrWhiteSpace(descriptor.ProviderId))
                throw new ArgumentException("ProviderCapabilityDescriptor with a valid ProviderId is required.");

            lock (SyncLock)
            {
                Descriptors[descriptor.ProviderId.Trim()] = descriptor;
            }
        }

        public static bool TryGet(string providerId, out ProviderCapabilityDescriptor descriptor)
        {
            descriptor = null;
            if (string.IsNullOrWhiteSpace(providerId)) return false;
            lock (SyncLock)
            {
                return Descriptors.TryGetValue(providerId.Trim(), out descriptor);
            }
        }

        public static IReadOnlyList<ProviderCapabilityDescriptor> GetAll(XraiProviderCategory? category = null)
        {
            var list = new List<ProviderCapabilityDescriptor>();
            lock (SyncLock)
            {
                foreach (var d in Descriptors.Values)
                {
                    if (!category.HasValue || d.Category == category.Value)
                        list.Add(d);
                }
            }
            return list;
        }

        private static void RegisterDefaults()
        {
            Register(new ProviderCapabilityDescriptor
            {
                ProviderId = "mock",
                DisplayName = "Mock Provider (Deterministic)",
                Category = XraiProviderCategory.Llm,
                IsLocal = true,
                RequiresApiKey = false,
                SupportsStreaming = false,
                SupportsStructuredOutput = true,
                SupportsModelDiscovery = false,
                DocumentationNote = "Offline deterministic provider for testing and Quick Builder validation."
            });
            Register(new ProviderCapabilityDescriptor
            {
                ProviderId = "ollama",
                DisplayName = "Ollama (Local)",
                Category = XraiProviderCategory.Llm,
                IsLocal = true,
                RequiresApiKey = false,
                SupportsStreaming = true,
                SupportsStructuredOutput = true,
                SupportsJsonSchema = true,
                SupportsToolCalling = true,
                SupportsVision = true,
                SupportsEmbeddings = true,
                SupportsModelDiscovery = true,
                SupportsReasoningControls = true,
                DefaultContextWindowTokens = 8192,
                DocumentationNote = "Local Ollama server (default http://127.0.0.1:11434)."
            });
            Register(new ProviderCapabilityDescriptor
            {
                ProviderId = "openai_compatible",
                DisplayName = "OpenAI-Compatible Endpoint",
                Category = XraiProviderCategory.Llm,
                IsLocal = false,
                RequiresApiKey = true,
                ApiKeyEnvVarName = "XRAI_AI_BEARER_TOKEN",
                SupportsStreaming = true,
                SupportsStructuredOutput = true,
                SupportsJsonSchema = true,
                SupportsToolCalling = true,
                SupportsModelDiscovery = true,
                DefaultContextWindowTokens = 8192,
                DocumentationNote = "Works with OpenAI, LM Studio, vLLM, and llama.cpp compatible HTTP endpoints."
            });
            foreach (var entry in new[] { ("gemini", "Gemini", "GEMINI_API_KEY"), ("claude", "Claude", "ANTHROPIC_API_KEY"), ("azure_openai", "Azure OpenAI", "AZURE_OPENAI_API_KEY") })
                Register(new ProviderCapabilityDescriptor
                {
                    ProviderId = entry.Item1, DisplayName = entry.Item2, Category = XraiProviderCategory.Llm,
                    RequiresApiKey = true, ApiKeyEnvVarName = entry.Item3, SupportsStreaming = true,
                    SupportsStructuredOutput = true, SupportsVision = true, SupportsToolCalling = false,
                    SupportsModelDiscovery = entry.Item1 != "azure_openai",
                    DocumentationNote = "Native HTTP execution; configure the provider root endpoint and a supported model/deployment. Cloud live acceptance requires credentials. Structured JSON is validated locally; no JSON Schema guarantee."
                });
            Register(new ProviderCapabilityDescriptor
            {
                ProviderId = "generic_rest",
                DisplayName = "Generic REST Provider",
                Category = XraiProviderCategory.Llm,
                IsLocal = false,
                RequiresApiKey = false,
                ApiKeyEnvVarName = "XRAI_AI_BEARER_TOKEN",
                SupportsStreaming = false,
                SupportsStructuredOutput = false,
                SupportsModelDiscovery = false,
                DocumentationNote = "Configurable HTTP/JSON endpoint for custom backends."
            });
        }
    }
}
