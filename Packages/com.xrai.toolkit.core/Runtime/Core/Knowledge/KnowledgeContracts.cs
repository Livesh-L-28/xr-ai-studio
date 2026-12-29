using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using XRAI.Toolkit.Runtime.Contracts;

namespace XRAI.Toolkit.Runtime.Knowledge
{
    [JsonConverter(typeof(StringEnumConverter))]
    public enum KnowledgeRetrievalStatus
    {
        Succeeded,
        Empty,
        Unsupported,
        Failed,
        TimedOut,
        Cancelled
    }

    [Serializable]
    public sealed class KnowledgeConfiguration
    {
        public string KnowledgeBaseId { get; set; } = string.Empty;
        public int DefaultTopK { get; set; } = 4;
        public bool RequireCitations { get; set; } = true;
        public bool AllowCombinedEndpointFallback { get; set; } = true;
    }

    [Serializable]
    public sealed class KnowledgeQuery
    {
        [JsonProperty("query_id")]
        public string QueryId { get; set; } = Guid.NewGuid().ToString("N");

        [JsonProperty("knowledge_base_id")]
        public string KnowledgeBaseId { get; set; } = string.Empty;

        [JsonProperty("query_text")]
        public string QueryText { get; set; } = string.Empty;

        [JsonProperty("top_k")]
        public int TopK { get; set; } = 4;

        [JsonProperty("filters")]
        public Dictionary<string, string> Filters { get; set; } = new Dictionary<string, string>();
    }

    [Serializable]
    public sealed class KnowledgeEvidence
    {
        [JsonProperty("document_id")]
        public string DocumentId { get; set; } = string.Empty;

        [JsonProperty("chunk_id")]
        public string ChunkId { get; set; } = string.Empty;

        [JsonProperty("source_title")]
        public string SourceTitle { get; set; } = string.Empty;

        [JsonProperty("page_label")]
        public string PageLabel { get; set; } = string.Empty;

        [JsonProperty("content")]
        public string Content { get; set; } = string.Empty;

        [JsonProperty("relevance_score")]
        public float? RelevanceScore { get; set; }

        [JsonProperty("provenance")]
        public string Provenance { get; set; } = string.Empty;
    }

    [Serializable]
    public sealed class KnowledgeRetrievalResult
    {
        [JsonProperty("query_id")]
        public string QueryId { get; set; } = string.Empty;

        [JsonProperty("supported")]
        public bool Supported { get; set; } = true;

        [JsonProperty("status")]
        public KnowledgeRetrievalStatus Status { get; set; } = KnowledgeRetrievalStatus.Empty;

        [JsonProperty("evidence")]
        public List<KnowledgeEvidence> Evidence { get; set; } = new List<KnowledgeEvidence>();

        [JsonProperty("error")]
        public AiError Error { get; set; }

        [JsonProperty("retrieval_attempts")]
        public int RetrievalAttempts { get; set; }

        [JsonProperty("latency_ms")]
        public double LatencyMs { get; set; }
    }

    public sealed class CitationMetadata
    {
        public string ChunkId { get; }
        public string DocumentId { get; }
        public string SourceTitle { get; }
        public string PageLabel { get; }
        public bool ResolvesToEvidence { get; }
        public bool IsDuplicate { get; }

        public CitationMetadata(string chunkId, string documentId, string sourceTitle, string pageLabel, bool resolvesToEvidence, bool isDuplicate)
        {
            ChunkId = chunkId;
            DocumentId = documentId;
            SourceTitle = sourceTitle;
            PageLabel = pageLabel;
            ResolvesToEvidence = resolvesToEvidence;
            IsDuplicate = isDuplicate;
        }
    }

    public interface IKnowledgeProvider
    {
        string ProviderName { get; }
        bool SupportsDirectRetrieval { get; }
        Task<KnowledgeRetrievalResult> RetrieveAsync(KnowledgeQuery query, CancellationToken cancellationToken);
    }
}
