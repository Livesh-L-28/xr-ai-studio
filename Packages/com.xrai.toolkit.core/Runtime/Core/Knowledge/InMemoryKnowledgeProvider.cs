using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace XRAI.Toolkit.Runtime.Knowledge
{
    /// <summary>
    /// Deterministic in-memory knowledge provider for unit tests and public domain samples.
    /// Does not require a vector database or external embedding service.
    /// </summary>
    public sealed class InMemoryKnowledgeProvider : IKnowledgeProvider
    {
        private readonly List<KnowledgeEvidence> _corpus;
        private readonly bool _supportsDirectRetrieval;

        public string ProviderName => "InMemoryKnowledgeProvider";
        public bool SupportsDirectRetrieval => _supportsDirectRetrieval;

        public InMemoryKnowledgeProvider(IEnumerable<KnowledgeEvidence> corpus, bool supportsDirectRetrieval = true)
        {
            _corpus = corpus != null ? new List<KnowledgeEvidence>(corpus) : new List<KnowledgeEvidence>();
            _supportsDirectRetrieval = supportsDirectRetrieval;
        }

        public Task<KnowledgeRetrievalResult> RetrieveAsync(KnowledgeQuery query, CancellationToken cancellationToken)
        {
            if (query == null)
            {
                throw new ArgumentNullException(nameof(query));
            }

            cancellationToken.ThrowIfCancellationRequested();

            if (!_supportsDirectRetrieval)
            {
                return Task.FromResult(new KnowledgeRetrievalResult
                {
                    QueryId = query.QueryId,
                    Supported = false,
                    Status = KnowledgeRetrievalStatus.Unsupported,
                    Evidence = new List<KnowledgeEvidence>()
                });
            }

            var sw = Stopwatch.StartNew();
            string[] tokens = (query.QueryText ?? string.Empty)
                .ToLowerInvariant()
                .Split(new[] { ' ', '?', '.', ',', '!', ';', ':' }, StringSplitOptions.RemoveEmptyEntries)
                .Where(t => t.Length >= 3)
                .Distinct()
                .ToArray();

            var scored = new List<(KnowledgeEvidence ev, float score)>();
            foreach (KnowledgeEvidence ev in _corpus)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (ev == null || !ConfiguredKnowledgeProvider.MatchesFilters(ev, query.Filters)) continue;
                if (!string.IsNullOrWhiteSpace(query.KnowledgeBaseId) &&
                    !string.IsNullOrWhiteSpace(ev.Provenance) &&
                    !string.Equals(ev.Provenance, query.KnowledgeBaseId, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string haystack = $"{ev.SourceTitle} {ev.Content}".ToLowerInvariant();
                int hits = tokens.Count(t => haystack.Contains(t));
                if (hits > 0)
                {
                    scored.Add((ev, (float)hits / Math.Max(1, tokens.Length)));
                }
            }

            int topK = query.TopK > 0 ? query.TopK : 4;
            List<KnowledgeEvidence> top = scored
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

            sw.Stop();
            return Task.FromResult(new KnowledgeRetrievalResult
            {
                QueryId = query.QueryId,
                Supported = true,
                Status = top.Count > 0 ? KnowledgeRetrievalStatus.Succeeded : KnowledgeRetrievalStatus.Empty,
                Evidence = top,
                LatencyMs = sw.Elapsed.TotalMilliseconds
            });
        }
    }
}
