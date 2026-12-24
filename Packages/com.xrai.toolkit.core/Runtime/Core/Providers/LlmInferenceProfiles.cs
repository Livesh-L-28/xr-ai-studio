using System;

namespace XRAI.Toolkit.Runtime.Providers
{
    public enum LlmInferenceProfileKind
    {
        FastAssistant,
        BalancedAssistant,
        ReasoningAgent,
        StructuredWorkflowGenerator,
        Custom
    }

    /// <summary>
    /// Evidence-backed default LLM inference profiles derived from live Ollama benchmarks
    /// on this workstation (qwen3:4b vs llama3.2:3b).
    /// Non-reasoning models (e.g. llama3.2:3b) are defaulted for Fast/Balanced/Structured profiles
    /// because qwen3:4b spent 128/128 tokens inside &lt;think&gt; tags with empty visible output
    /// under tight token budgets.
    /// </summary>
    public static class LlmInferenceProfiles
    {
        public static LlmGenerationOptions Create(LlmInferenceProfileKind kind, string endpointUrl = "http://127.0.0.1:11434")
        {
            switch (kind)
            {
                case LlmInferenceProfileKind.FastAssistant:
                    return new LlmGenerationOptions
                    {
                        ProviderKind = LlmProviderKind.Ollama,
                        EndpointUrl = endpointUrl,
                        Model = "llama3.2:3b",
                        Temperature = 0.2f,
                        MaxTokens = 256,
                        ContextWindowTokens = 4096,
                        TimeoutSeconds = 30f,
                        DisableReasoning = true
                    };
                case LlmInferenceProfileKind.BalancedAssistant:
                    return new LlmGenerationOptions
                    {
                        ProviderKind = LlmProviderKind.Ollama,
                        EndpointUrl = endpointUrl,
                        Model = "llama3.2:3b",
                        Temperature = 0.3f,
                        MaxTokens = 512,
                        ContextWindowTokens = 8192,
                        TimeoutSeconds = 45f,
                        DisableReasoning = true
                    };
                case LlmInferenceProfileKind.ReasoningAgent:
                    return new LlmGenerationOptions
                    {
                        ProviderKind = LlmProviderKind.Ollama,
                        EndpointUrl = endpointUrl,
                        Model = "qwen3:4b",
                        Temperature = 0.4f,
                        MaxTokens = 2048,
                        ContextWindowTokens = 8192,
                        TimeoutSeconds = 90f,
                        DisableReasoning = false
                    };
                case LlmInferenceProfileKind.StructuredWorkflowGenerator:
                    return new LlmGenerationOptions
                    {
                        ProviderKind = LlmProviderKind.Ollama,
                        EndpointUrl = endpointUrl,
                        Model = "llama3.2:3b",
                        Temperature = 0.1f,
                        MaxTokens = 1024,
                        ContextWindowTokens = 8192,
                        TimeoutSeconds = 60f,
                        StructuredJsonOutput = true,
                        DisableReasoning = true
                    };
                default:
                    return new LlmGenerationOptions
                    {
                        ProviderKind = LlmProviderKind.Ollama,
                        EndpointUrl = endpointUrl,
                        Model = "llama3.2:3b"
                    };
            }
        }
    }
}
