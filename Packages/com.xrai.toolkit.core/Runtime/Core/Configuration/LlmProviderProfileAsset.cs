using System;
using System.Collections.Generic;
using UnityEngine;
using XRAI.Toolkit.Runtime.Providers;

namespace XRAI.Toolkit.Runtime.Configuration
{
    [CreateAssetMenu(fileName = "LlmProviderProfile", menuName = "XR AI Toolkit/Profiles/LLM Provider Profile")]
    public sealed class LlmProviderProfileAsset : XraiVersionedProfileAsset
    {
        public LlmProviderKind providerKind = LlmProviderKind.Ollama;
        public string endpointUrl = "http://127.0.0.1:11434";
        public string model = "qwen3:4b";
        public string azureApiVersion = "2024-10-21";
        public string bearerEnvVarName = "XRAI_AI_BEARER_TOKEN";
        [Range(0f, 2f)] public float temperature = 0.2f;
        [Range(0f, 1f)] public float topP = 0.9f;
        public int maxOutputTokens = 512;
        public int contextWindowTokens = 4096;
        public bool streaming = true;
        public float timeoutSeconds = 30f;
        public int maxRetries = 1;
        public string[] stopSequences = Array.Empty<string>();
        public bool structuredJsonOutput = false;
        public bool disableReasoning = true;
        [Header("Provider Routing")]
        [Range(0f, 5f)] public float routingQualityScore = 3f;
        [Min(0f)] public float routingExpectedLatencyMs = 1000f;
        [Min(0f)] public float routingCostPer1KTokens;
        public bool routingSupportsVision;
        public bool routingSupportsToolCalling;
        public string[] routingTaskTypes = Array.Empty<string>();

        public override void ResetToDefaults()
        {
            providerKind = LlmProviderKind.Ollama;
            endpointUrl = "http://127.0.0.1:11434";
            model = "qwen3:4b";
            azureApiVersion = "2024-10-21";
            bearerEnvVarName = "XRAI_AI_BEARER_TOKEN";
            temperature = 0.2f;
            topP = 0.9f;
            maxOutputTokens = 512;
            contextWindowTokens = 4096;
            streaming = true;
            timeoutSeconds = 30f;
            maxRetries = 1;
            structuredJsonOutput = false;
            disableReasoning = true;
            routingQualityScore = 3f;
            routingExpectedLatencyMs = 1000f;
            routingCostPer1KTokens = 0f;
            routingSupportsVision = false;
            routingSupportsToolCalling = false;
            routingTaskTypes = Array.Empty<string>();
        }
    }
}
