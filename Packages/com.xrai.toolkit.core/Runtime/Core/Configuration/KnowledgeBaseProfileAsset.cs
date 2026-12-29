using System;
using System.Collections.Generic;
using UnityEngine;
using XRAI.Toolkit.Runtime.Providers;

namespace XRAI.Toolkit.Runtime.Configuration
{
    [CreateAssetMenu(fileName = "KnowledgeBaseProfile", menuName = "XR AI Toolkit/Profiles/Knowledge Base Profile")]
    public sealed class KnowledgeBaseProfileAsset : XraiVersionedProfileAsset
    {
        public string knowledgeBaseId = "kb-default";
        public string documentPath = string.Empty;
        public string documentParserEndpoint = string.Empty;
        public string documentParserTokenEnvVar = string.Empty;
        public string ocrProviderId = string.Empty; // Empty explicitly disables scan/image OCR in RAG workflows.
        public string chunkingMode = "fixed";
        public string retrievalMode = "lexical"; // lexical | semantic | hybrid | external_rag
        public int chunkSizeChars = 400;
        public int chunkOverlapChars = 60;
        public int topK = 4;
        public float minScoreThreshold = 0.0f;
        public int maxEvidenceTokens = 1000;
        public EmbeddingProviderProfileAsset embeddingProfile;
        public string vectorBackend = "faiss";
        public string vectorServiceUrl = string.Empty;
        public string vectorTokenEnvVarName = string.Empty;
    }
}
