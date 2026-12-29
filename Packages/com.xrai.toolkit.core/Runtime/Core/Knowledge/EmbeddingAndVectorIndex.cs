using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using XRAI.Toolkit.Runtime.Providers;

namespace XRAI.Toolkit.Runtime.Knowledge
{
    public enum RetrievalMode
    {
        Lexical,
        SemanticVector,
        Hybrid,
        ExternalRag
    }

    public interface IEmbeddingProvider
    {
        string ProviderName { get; }
        Task<float[]> EmbedAsync(string text, CancellationToken cancellationToken = default);
    }

    public sealed class OllamaEmbeddingProvider : IEmbeddingProvider
    {
        private static readonly HttpClient SharedClient = new HttpClient();
        private readonly string _endpointUrl;
        private readonly string _model;

        public string ProviderName => $"OllamaEmbedding({ _model })";

        public OllamaEmbeddingProvider(string endpointUrl = "http://127.0.0.1:11434", string model = "nomic-embed-text")
        {
            _endpointUrl = (endpointUrl ?? "http://127.0.0.1:11434").TrimEnd('/');
            _model = string.IsNullOrWhiteSpace(model) ? "nomic-embed-text" : model.Trim();
        }

        public async Task<float[]> EmbedAsync(string text, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(text)) return Array.Empty<float>();
            var payload = new JObject { ["model"] = _model, ["input"] = text };
            using (var req = new HttpRequestMessage(HttpMethod.Post, $"{_endpointUrl}/api/embed"))
            {
                req.Content = new StringContent(payload.ToString(), Encoding.UTF8, "application/json");
                using (HttpResponseMessage resp = await SharedClient.SendAsync(req, cancellationToken).ConfigureAwait(false))
                {
                    string body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if (!resp.IsSuccessStatusCode)
                    {
                        throw new InvalidOperationException($"Ollama /api/embed returned HTTP {(int)resp.StatusCode}: {body}");
                    }
                    JObject obj = JObject.Parse(body);
                    JArray arr = (obj["embeddings"] as JArray)?[0] as JArray ?? obj["embedding"] as JArray;
                    if (arr == null || arr.Count == 0)
                        throw new InvalidOperationException("Ollama embedding response contained no vector.");
                    return arr.Select(v => v.Value<float>()).ToArray();
                }
            }
        }
    }

    public sealed class OpenAiEmbeddingProvider : IEmbeddingProvider
    {
        private static readonly HttpClient SharedClient = new HttpClient();
        private readonly string _endpointUrl;
        private readonly string _model;
        private readonly ICredentialProvider _creds;

        public string ProviderName => $"OpenAiEmbedding({ _model })";

        public OpenAiEmbeddingProvider(string endpointUrl, string model = "text-embedding-3-small", ICredentialProvider creds = null)
        {
            _endpointUrl = (endpointUrl ?? string.Empty).TrimEnd('/');
            _model = string.IsNullOrWhiteSpace(model) ? "text-embedding-3-small" : model.Trim();
            _creds = creds;
        }

        public async Task<float[]> EmbedAsync(string text, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(text)) return Array.Empty<float>();
            string url = _endpointUrl.EndsWith("/v1/embeddings", StringComparison.OrdinalIgnoreCase)
                ? _endpointUrl
                : _endpointUrl + "/v1/embeddings";
            var payload = new JObject { ["model"] = _model, ["input"] = text };
            using (var req = new HttpRequestMessage(HttpMethod.Post, url))
            {
                string tok = _creds?.GetBearerToken();
                if (!string.IsNullOrWhiteSpace(tok))
                    req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tok);
                req.Content = new StringContent(payload.ToString(), Encoding.UTF8, "application/json");
                using (HttpResponseMessage resp = await SharedClient.SendAsync(req, cancellationToken).ConfigureAwait(false))
                {
                    string body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if (!resp.IsSuccessStatusCode)
                        throw new InvalidOperationException($"Embeddings endpoint returned HTTP {(int)resp.StatusCode}.");
                    JObject obj = JObject.Parse(body);
                    JArray arr = obj["data"]?[0]?["embedding"] as JArray;
                    if (arr == null || arr.Count == 0)
                        throw new InvalidOperationException("Embeddings response contained no vector.");
                    return arr.Select(v => v.Value<float>()).ToArray();
                }
            }
        }
    }

    [Serializable]
    public sealed class IndexedVectorChunk
    {
        public KnowledgeEvidence Evidence = new KnowledgeEvidence();
        public float[] Embedding = Array.Empty<float>();
    }

    /// <summary>
    /// Local cosine-similarity vector index with JSON persistence, duplicate detection,
    /// document removal, and reindexing.
    /// </summary>
    public sealed class VectorKnowledgeIndex : IKnowledgeProvider
    {
        private readonly List<IndexedVectorChunk> _chunks = new List<IndexedVectorChunk>();
        private readonly IEmbeddingProvider _embeddingProvider;
        private readonly float _minScoreThreshold;

        public string ProviderName => $"VectorKnowledgeIndex({_embeddingProvider?.ProviderName ?? "none"})";
        public bool SupportsDirectRetrieval => _embeddingProvider != null;
        public IReadOnlyList<IndexedVectorChunk> Chunks => _chunks;

        public VectorKnowledgeIndex(IEmbeddingProvider embeddingProvider, float minScoreThreshold = 0.0f)
        {
            _embeddingProvider = embeddingProvider;
            _minScoreThreshold = minScoreThreshold;
        }

        public async Task<int> IndexChunksAsync(IEnumerable<KnowledgeEvidence> chunks, CancellationToken cancellationToken = default)
        {
            if (_embeddingProvider == null)
                throw new InvalidOperationException("Semantic indexing requires an IEmbeddingProvider.");
            if (chunks == null) return 0;

            int added = 0;
            foreach (KnowledgeEvidence ev in chunks)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (ev == null || string.IsNullOrWhiteSpace(ev.Content)) continue;
                // Duplicate detection by DocumentId + ChunkId
                if (_chunks.Any(c => c.Evidence.DocumentId == ev.DocumentId && c.Evidence.ChunkId == ev.ChunkId))
                    continue;
                float[] vec = await _embeddingProvider.EmbedAsync(ev.Content, cancellationToken).ConfigureAwait(false);
                _chunks.Add(new IndexedVectorChunk { Evidence = ev, Embedding = vec });
                added++;
            }
            return added;
        }

        public int RemoveDocument(string documentId)
            => _chunks.RemoveAll(c => string.Equals(c.Evidence.DocumentId, documentId, StringComparison.OrdinalIgnoreCase));

        public void SaveToFile(string filePath)
        {
            string dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(filePath, JsonConvert.SerializeObject(_chunks, Formatting.Indented));
        }

        public void LoadFromFile(string filePath)
        {
            if (!File.Exists(filePath)) return;
            var loaded = JsonConvert.DeserializeObject<List<IndexedVectorChunk>>(File.ReadAllText(filePath));
            _chunks.Clear();
            if (loaded != null) _chunks.AddRange(loaded);
        }

        public async Task<KnowledgeRetrievalResult> RetrieveAsync(KnowledgeQuery query, CancellationToken cancellationToken)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (_embeddingProvider == null)
            {
                return new KnowledgeRetrievalResult
                {
                    QueryId = query.QueryId,
                    Supported = false,
                    Status = KnowledgeRetrievalStatus.Unsupported
                };
            }

            float[] qVec = await _embeddingProvider.EmbedAsync(query.QueryText ?? string.Empty, cancellationToken).ConfigureAwait(false);
            int topK = query.TopK > 0 ? query.TopK : 4;

            List<KnowledgeEvidence> hits = _chunks
                .Where(c => ConfiguredKnowledgeProvider.MatchesFilters(c.Evidence, query.Filters))
                .Where(c => string.IsNullOrWhiteSpace(query.KnowledgeBaseId) ||
                            string.IsNullOrWhiteSpace(c.Evidence.Provenance) ||
                            string.Equals(c.Evidence.Provenance, query.KnowledgeBaseId, StringComparison.OrdinalIgnoreCase))
                .Select(c => (ev: c.Evidence, score: CosineSimilarity(qVec, c.Embedding)))
                .Where(x => x.score >= _minScoreThreshold)
                .OrderByDescending(x => x.score)
                .Take(topK)
                .Select(x => new KnowledgeEvidence
                {
                    DocumentId = x.ev.DocumentId,
                    ChunkId = x.ev.ChunkId,
                    SourceTitle = x.ev.SourceTitle,
                    PageLabel = x.ev.PageLabel,
                    Content = x.ev.Content,
                    RelevanceScore = x.score,
                    Provenance = x.ev.Provenance
                })
                .ToList();

            return new KnowledgeRetrievalResult
            {
                QueryId = query.QueryId,
                Supported = true,
                Status = hits.Count > 0 ? KnowledgeRetrievalStatus.Succeeded : KnowledgeRetrievalStatus.Empty,
                Evidence = hits
            };
        }

        public static float CosineSimilarity(float[] a, float[] b)
        {
            if (a == null || b == null || a.Length == 0 || a.Length != b.Length) return 0f;
            double dot = 0, na = 0, nb = 0;
            for (int i = 0; i < a.Length; i++)
            {
                dot += a[i] * b[i];
                na += a[i] * a[i];
                nb += b[i] * b[i];
            }
            double denom = Math.Sqrt(na) * Math.Sqrt(nb);
            return denom > 1e-8 ? (float)(dot / denom) : 0f;
        }
    }

    /// <summary>
    /// Combines lexical retrieval and semantic vector retrieval using weighted fusion.
    /// </summary>
    public sealed class HybridKnowledgeProvider : IKnowledgeProvider
    {
        private readonly InMemoryKnowledgeProvider _lexical;
        private readonly VectorKnowledgeIndex _semantic;
        private readonly float _semanticWeight;

        public string ProviderName => "HybridKnowledgeProvider(Lexical+Semantic)";
        public bool SupportsDirectRetrieval => _lexical != null && _semantic != null && _semantic.SupportsDirectRetrieval;

        public HybridKnowledgeProvider(InMemoryKnowledgeProvider lexical, VectorKnowledgeIndex semantic, float semanticWeight = 0.6f)
        {
            _lexical = lexical;
            _semantic = semantic;
            _semanticWeight = Math.Clamp(semanticWeight, 0f, 1f);
        }

        public async Task<KnowledgeRetrievalResult> RetrieveAsync(KnowledgeQuery query, CancellationToken cancellationToken)
        {
            if (!SupportsDirectRetrieval)
            {
                return new KnowledgeRetrievalResult { QueryId = query?.QueryId ?? "", Supported = false, Status = KnowledgeRetrievalStatus.Unsupported };
            }

            KnowledgeRetrievalResult lexRes = await _lexical.RetrieveAsync(query, cancellationToken).ConfigureAwait(false);
            KnowledgeRetrievalResult semRes = await _semantic.RetrieveAsync(query, cancellationToken).ConfigureAwait(false);

            var combined = new Dictionary<string, (KnowledgeEvidence ev, float score)>(StringComparer.Ordinal);
            float lexWeight = 1f - _semanticWeight;

            foreach (KnowledgeEvidence ev in lexRes.Evidence)
            {
                string key = $"{ev.DocumentId}::{ev.ChunkId}";
                combined[key] = (ev, (ev.RelevanceScore ?? 0f) * lexWeight);
            }
            foreach (KnowledgeEvidence ev in semRes.Evidence)
            {
                string key = $"{ev.DocumentId}::{ev.ChunkId}";
                float semScore = ev.RelevanceScore ?? 0f;
                if (combined.TryGetValue(key, out var existing))
                {
                    combined[key] = (ev, existing.score + semScore * _semanticWeight);
                }
                else
                {
                    combined[key] = (ev, semScore * _semanticWeight);
                }
            }

            int topK = query.TopK > 0 ? query.TopK : 4;
            List<KnowledgeEvidence> merged = combined.Values
                .OrderByDescending(x => x.score)
                .Take(topK)
                .Select(x => new KnowledgeEvidence
                {
                    DocumentId = x.ev.DocumentId,
                    ChunkId = x.ev.ChunkId,
                    SourceTitle = x.ev.SourceTitle,
                    PageLabel = x.ev.PageLabel,
                    Content = x.ev.Content,
                    RelevanceScore = x.score,
                    Provenance = x.ev.Provenance
                })
                .ToList();

            return new KnowledgeRetrievalResult
            {
                QueryId = query.QueryId,
                Supported = true,
                Status = merged.Count > 0 ? KnowledgeRetrievalStatus.Succeeded : KnowledgeRetrievalStatus.Empty,
                Evidence = merged
            };
        }
    }
}
