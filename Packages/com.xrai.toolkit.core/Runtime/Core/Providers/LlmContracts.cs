using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace XRAI.Toolkit.Runtime.Providers
{
    public enum LlmProviderKind
    {
        Mock,
        GenericRest,
        Ollama,
        OpenAiCompatible,
        Gemini,
        Claude,
        AzureOpenAi
    }

    [Serializable]
    public sealed class LlmGenerationOptions
    {
        public LlmProviderKind ProviderKind = LlmProviderKind.Mock;
        public string EndpointUrl = "http://127.0.0.1:11434";
        public string Model = "qwen3:4b";
        public float Temperature = 0.2f;
        public float TopP = 0.9f;
        public int TopK = 40;
        public int Seed = -1;
        public int MaxTokens = 512;
        public int ContextWindowTokens = 4096;
        public string SystemPrompt = "You are a concise, safety-focused XR procedural assistant.";
        public float TimeoutSeconds = 30f;
        public bool StructuredJsonOutput = false;
        public bool DisableReasoning = true;
        public string[] StopSequences = Array.Empty<string>();
        public string AzureApiVersion = "2024-10-21";
        public string BearerEnvVarName = "XRAI_AI_BEARER_TOKEN";
    }

    public sealed class LlmModelDiscoveryResult
    {
        public bool Success { get; set; }
        public List<string> Models { get; set; } = new List<string>();
        public string ErrorMessage { get; set; } = string.Empty;
        public double LatencyMs { get; set; }
    }

    public interface ILlmModelDiscoveryProvider
    {
        Task<LlmModelDiscoveryResult> DiscoverModelsAsync(CancellationToken cancellationToken = default);
    }
}
