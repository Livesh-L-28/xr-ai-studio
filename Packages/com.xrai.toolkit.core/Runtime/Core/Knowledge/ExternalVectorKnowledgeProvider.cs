using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace XRAI.Toolkit.Runtime.Knowledge
{
    /// <summary>Composable semantic RAG provider. Caller owns the embedding and database clients.
    /// Indexing is explicit; retrieval never re-embeds documents or silently falls back to keyword search.</summary>
    public sealed class ExternalVectorKnowledgeProvider : IKnowledgeProvider
    {
        private readonly IVectorDatabaseAdapter _database;
        private readonly IEmbeddingProvider _embeddings;
        private readonly float _threshold;

        public ExternalVectorKnowledgeProvider(IVectorDatabaseAdapter database, IEmbeddingProvider embeddings, float threshold = 0f)
        {
            _database = database ?? throw new ArgumentNullException(nameof(database));
            _embeddings = embeddings ?? throw new ArgumentNullException(nameof(embeddings));
            _threshold = threshold;
        }

        public string ProviderName => _database.AdapterName + "/" + _embeddings.ProviderName;
        public bool SupportsDirectRetrieval => true;

        public async Task<int> IndexChunksAsync(string collection, IEnumerable<KnowledgeEvidence> chunks, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(collection)) throw new ArgumentException("Knowledge base ID is required.");
            var records = new List<VectorUpsertRecord>();
            int indexed = 0;
            foreach (var item in chunks ?? Enumerable.Empty<KnowledgeEvidence>())
            {
                ct.ThrowIfCancellationRequested();
                if (item == null || string.IsNullOrWhiteSpace(item.Content)) continue;
                if (string.IsNullOrWhiteSpace(item.DocumentId) || string.IsNullOrWhiteSpace(item.ChunkId))
                    throw new ArgumentException("A document and chunk ID are required for every indexed record.");
                var embedding = await _embeddings.EmbedAsync(item.Content, ct).ConfigureAwait(false);
                ValidateEmbedding(embedding);
                records.Add(new VectorUpsertRecord
                {
                    Id = item.DocumentId.Length + ":" + item.DocumentId + item.ChunkId,
                    Content = item.Content,
                    Vector = embedding,
                    Metadata = new Dictionary<string, string>
                    {
                        ["document_id"] = item.DocumentId,
                        ["chunk_id"] = item.ChunkId,
                        ["source_title"] = item.SourceTitle ?? "",
                        ["page_label"] = item.PageLabel ?? ""
                    }
                });
                indexed++;
                if (records.Count >= 128)
                {
                    await _database.UpsertAsync(collection, records, ct).ConfigureAwait(false);
                    records.Clear();
                }
            }
            if (records.Count > 0) await _database.UpsertAsync(collection, records, ct).ConfigureAwait(false);
            return indexed;
        }

        public async Task<KnowledgeRetrievalResult> RetrieveAsync(KnowledgeQuery query, CancellationToken ct)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (string.IsNullOrWhiteSpace(query.KnowledgeBaseId))
                throw new ArgumentException("Knowledge base ID is required.");
            var managed = _database as IManagedVectorDatabaseAdapter;
            bool filtered = query.Filters != null && query.Filters.Count > 0;
            if (filtered && managed == null)
                throw new NotSupportedException("The configured vector adapter does not support server-side metadata filters.");
            var vector = await _embeddings.EmbedAsync(query.QueryText, ct).ConfigureAwait(false);
            ValidateEmbedding(vector);
            int topK = Math.Max(1, Math.Min(100, query.TopK));
            var matches = filtered
                ? await managed.QueryFilteredAsync(query.KnowledgeBaseId, vector, topK, query.Filters, ct).ConfigureAwait(false)
                : await _database.QueryAsync(query.KnowledgeBaseId, vector, topK, ct).ConfigureAwait(false);
            // Fail closed if an outdated or incompatible server ignores filters.
            if (filtered && matches.Any(item => item == null || item.Metadata == null ||
                query.Filters.Any(filter => !item.Metadata.TryGetValue(filter.Key, out var value) || value != filter.Value)))
                throw new InvalidOperationException("Vector service returned evidence outside the requested metadata filters.");
            var evidence = matches.Where(x => x != null && x.Score >= _threshold).Select(x => new KnowledgeEvidence
            {
                DocumentId = x.DocumentId, ChunkId = x.ChunkId, Content = x.Content,
                SourceTitle = ReadMetadata(x, "source_title"), PageLabel = ReadMetadata(x, "page_label"),
                RelevanceScore = (float)x.Score, Provenance = query.KnowledgeBaseId
            }).ToList();
            return new KnowledgeRetrievalResult
            {
                QueryId = query.QueryId, Supported = true, Evidence = evidence,
                Status = evidence.Count > 0 ? KnowledgeRetrievalStatus.Succeeded : KnowledgeRetrievalStatus.Empty
            };
        }

        private static string ReadMetadata(RankedEvidenceItem item, string key) =>
            item.Metadata != null && item.Metadata.TryGetValue(key, out var value) ? value : string.Empty;

        private static void ValidateEmbedding(float[] value)
        {
            if (value == null || value.Length == 0 || value.Any(v => float.IsNaN(v) || float.IsInfinity(v)) ||
                !value.Any(v => v != 0f)) throw new InvalidOperationException("Embedding provider returned an invalid vector.");
        }
    }
}
