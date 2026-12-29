using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace XRAI.Toolkit.Runtime.Knowledge
{
    [Serializable]
    public sealed class RetrievalPipelineOptions
    {
        public bool ExpandQuery;
        public bool LexicalReranking;
        public int MaxQueries = 3;
        public int MaxContextCharacters;
        public int RerankCandidateCount = 16;
    }

    /// <summary>Bounded query expansion, evidence fusion, lexical reranking and context budgeting.
    /// This does not claim cross-encoder or model-based query transformation.</summary>
    public sealed class ConfiguredKnowledgeProvider : IKnowledgeProvider
    {
        private readonly IKnowledgeProvider _inner;
        private readonly RetrievalPipelineOptions _options;
        private readonly IQueryTransformProvider _transformer;
        private readonly IKnowledgeReranker _reranker;
        public string ProviderName => "Configured/" + _inner.ProviderName;
        public bool SupportsDirectRetrieval => _inner.SupportsDirectRetrieval;

        public ConfiguredKnowledgeProvider(IKnowledgeProvider inner, RetrievalPipelineOptions options, IQueryTransformProvider transformer = null, IKnowledgeReranker reranker = null)
        {
            _inner = inner ?? throw new ArgumentNullException(nameof(inner));
            _options = options ?? new RetrievalPipelineOptions();
            _transformer = transformer;
            _reranker = reranker;
        }

        public async Task<KnowledgeRetrievalResult> RetrieveAsync(KnowledgeQuery query, CancellationToken ct)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            ct.ThrowIfCancellationRequested();
            var timer = Stopwatch.StartNew();
            var queries = new List<string> { query.QueryText ?? string.Empty };
            if (_transformer != null && _options.MaxQueries > 1)
            {
                var transformed = await _transformer.TransformAsync(query.QueryText, Math.Min(7, _options.MaxQueries - 1), ct).ConfigureAwait(false);
                ct.ThrowIfCancellationRequested();
                foreach (string text in transformed)
                    if (!queries.Contains(text)) queries.Add(text);
            }
            if (_options.ExpandQuery)
            {
                var terms = QueryTransformAndRerankService.ExtractQueryTerms(query.QueryText);
                string reduced = string.Join(" ", terms);
                if (!string.IsNullOrWhiteSpace(reduced) && !queries.Contains(reduced)) queries.Add(reduced);
                foreach (var term in terms)
                    if (queries.Count < Math.Max(1, Math.Min(8, _options.MaxQueries)) && !queries.Contains(term)) queries.Add(term);
            }
            int limit = Math.Max(1, Math.Min(8, _options.MaxQueries));
            var evidence = new Dictionary<string, KnowledgeEvidence>(StringComparer.Ordinal);
            var scores = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (string text in queries.Take(limit))
            {
                ct.ThrowIfCancellationRequested();
                var request = new KnowledgeQuery
                {
                    QueryId = query.QueryId, KnowledgeBaseId = query.KnowledgeBaseId,
                    QueryText = text, TopK = _reranker == null ? Math.Max(1, Math.Min(100, query.TopK))
                        : Math.Max(1, Math.Min(32, Math.Max(query.TopK, _options.RerankCandidateCount))),
                    Filters = new Dictionary<string, string>(query.Filters ?? new Dictionary<string, string>())
                };
                var result = await _inner.RetrieveAsync(request, ct).ConfigureAwait(false);
                ct.ThrowIfCancellationRequested();
                if (result == null) throw new InvalidOperationException("Retrieval provider returned no result.");
                if (!result.Supported || (result.Status != KnowledgeRetrievalStatus.Succeeded && result.Status != KnowledgeRetrievalStatus.Empty))
                    return new KnowledgeRetrievalResult { QueryId = query.QueryId, Supported = result.Supported,
                        Status = result.Status, Error = result.Error, LatencyMs = timer.Elapsed.TotalMilliseconds };
                int rank = 0;
                foreach (var item in result.Evidence ?? new List<KnowledgeEvidence>())
                {
                    if (item == null || string.IsNullOrWhiteSpace(item.Content)) continue;
                    if (!MatchesFilters(item, request.Filters))
                        throw new InvalidOperationException("Retrieval evidence does not satisfy the requested metadata filters.");
                    string key = (item.DocumentId ?? "").Length + ":" + item.DocumentId + item.ChunkId;
                    if (!evidence.ContainsKey(key)) evidence.Add(key, Copy(item, item.Content));
                    scores[key] = (scores.TryGetValue(key, out var old) ? old : 0) + 1.0 / (60 + ++rank);
                }
            }
            var termsForRanking = QueryTransformAndRerankService.ExtractQueryTerms(query.QueryText);
            var ordered = evidence.Keys.OrderByDescending(key =>
                scores[key] + (_options.LexicalReranking && termsForRanking.Count > 0
                    ? (double)termsForRanking.Count(t => evidence[key].Content.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0) / termsForRanking.Count : 0));
            IReadOnlyList<KnowledgeEvidence> ranked = ordered.Select(key => evidence[key]).ToList();
            if (_reranker != null && ranked.Count > 0)
            {
                var candidates = ranked.Take(Math.Max(1, Math.Min(32, Math.Max(query.TopK, _options.RerankCandidateCount)))).ToList();
                ranked = await _reranker.RerankAsync(query.QueryText, candidates, Math.Max(1, Math.Min(32, query.TopK)), ct).ConfigureAwait(false);
                ct.ThrowIfCancellationRequested();
                if (ranked == null || ranked.Any(item => item == null || !MatchesFilters(item, query.Filters)))
                    throw new InvalidOperationException("Reranker returned invalid or out-of-filter evidence.");
            }
            var selected = new List<KnowledgeEvidence>();
            int remaining = _options.MaxContextCharacters <= 0 ? int.MaxValue : _options.MaxContextCharacters;
            foreach (var item in ranked.Take(Math.Max(1, Math.Min(100, query.TopK))))
            {
                ct.ThrowIfCancellationRequested();
                if (remaining <= 0) break;
                string content = item.Content.Length <= remaining ? item.Content : item.Content.Substring(0, remaining);
                selected.Add(Copy(item, content));
                remaining -= content.Length;
            }
            return new KnowledgeRetrievalResult { QueryId = query.QueryId, Supported = true, Evidence = selected,
                Status = selected.Count > 0 ? KnowledgeRetrievalStatus.Succeeded : KnowledgeRetrievalStatus.Empty,
                LatencyMs = timer.Elapsed.TotalMilliseconds };
        }

        internal static bool MatchesFilters(KnowledgeEvidence item, IDictionary<string, string> filters)
        {
            if (filters == null) return true;
            foreach (var filter in filters)
            {
                string value;
                switch (filter.Key)
                {
                    case "document_id": value = item.DocumentId; break;
                    case "chunk_id": value = item.ChunkId; break;
                    case "source_title": value = item.SourceTitle; break;
                    case "page_label": value = item.PageLabel; break;
                    case "provenance": value = item.Provenance; break;
                    default: return false;
                }
                if (!string.Equals(value, filter.Value, StringComparison.Ordinal)) return false;
            }
            return true;
        }

        private static KnowledgeEvidence Copy(KnowledgeEvidence item, string content) => new KnowledgeEvidence
        {
            DocumentId = item.DocumentId, ChunkId = item.ChunkId, SourceTitle = item.SourceTitle,
            PageLabel = item.PageLabel, Content = content, RelevanceScore = item.RelevanceScore, Provenance = item.Provenance
        };
    }
}
