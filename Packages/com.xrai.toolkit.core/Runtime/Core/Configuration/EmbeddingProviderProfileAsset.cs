using System;
using System.Collections.Generic;
using UnityEngine;
using XRAI.Toolkit.Runtime.Providers;

namespace XRAI.Toolkit.Runtime.Configuration
{
    [CreateAssetMenu(fileName = "EmbeddingProviderProfile", menuName = "XR AI Toolkit/Profiles/Embedding Provider Profile")]
    public sealed class EmbeddingProviderProfileAsset : XraiVersionedProfileAsset
    {
        public string providerType = "ollama"; // ollama | openai_compatible
        public string endpointUrl = "http://127.0.0.1:11434";
        public string model = "all-minilm:22m";
        public int expectedDimensions = 384;
        public int batchSize = 16;
        public float timeoutSeconds = 30f;
        public string bearerEnvVarName = "XRAI_AI_BEARER_TOKEN";
    }
}
