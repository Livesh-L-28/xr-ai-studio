using System;
using System.Collections.Generic;
using System.Linq;

namespace XRAI.Toolkit.Runtime.Knowledge
{
    public sealed class RankedEvidenceItem
    {
        public string DocumentId = string.Empty;
        public string ChunkId = string.Empty;
        public string Content = string.Empty;
        public double Score;
        public Dictionary<string, string> Metadata = new Dictionary<string, string>();
        public string Source = string.Empty; // "lexical", "semantic", "hybrid_rrf"
    }

    public sealed class HybridRetrievalResult
    {
        public bool HasSufficientEvidence;
        public List<RankedEvidenceItem> Items = new List<RankedEvidenceItem>();
        public string DiagnosticNote = string.Empty;
    }

    /// <summary>
    /// Combines lexical and semantic retrieval results using Reciprocal Rank Fusion (RRF),
    /// enforces configurable evidence thresholds, and explicitly flags insufficient evidence.
    /// </summary>
    public static class HybridRetrievalAndRrfService
    {
        public static HybridRetrievalResult FuseReciprocalRank(
            IReadOnlyList<RankedEvidenceItem> lexicalResults,
            IReadOnlyList<RankedEvidenceItem> semanticResults,
            int rrfK = 60,
            int topK = 5,
            double minEvidenceScore = 0.01)
        {
            if (rrfK <= 0) rrfK = 60;
            if (topK <= 0) topK = 5;

            var scores = new Dictionary<string, double>(StringComparer.Ordinal);
            var lookup = new Dictionary<string, RankedEvidenceItem>(StringComparer.Ordinal);

            Accumulate(lexicalResults, rrfK, scores, lookup);
            Accumulate(semanticResults, rrfK, scores, lookup);

            var fused = scores
                .OrderByDescending(kv => kv.Value)
                .Take(topK)
                .Select(kv =>
                {
                    var orig = lookup[kv.Key];
                    return new RankedEvidenceItem
                    {
                        DocumentId = orig.DocumentId,
                        ChunkId = orig.ChunkId,
                        Content = orig.Content,
                        Score = kv.Value,
                        Metadata = new Dictionary<string, string>(orig.Metadata ?? new Dictionary<string, string>()),
                        Source = "hybrid_rrf"
                    };
                })
                .ToList();

            bool sufficient = fused.Count > 0 && fused[0].Score >= minEvidenceScore;
            return new HybridRetrievalResult
            {
                HasSufficientEvidence = sufficient,
                Items = fused,
                DiagnosticNote = sufficient
                    ? $"Fused {fused.Count} evidence item(s) via RRF (k={rrfK})."
                    : "Insufficient evidence: top fused score did not meet threshold."
            };
        }

        private static void Accumulate(
            IReadOnlyList<RankedEvidenceItem> list,
            int rrfK,
            Dictionary<string, double> scores,
            Dictionary<string, RankedEvidenceItem> lookup)
        {
            if (list == null) return;
            for (int i = 0; i < list.Count; i++)
            {
                var item = list[i];
                if (item == null || string.IsNullOrWhiteSpace(item.ChunkId)) continue;
                double contribution = 1.0 / (rrfK + (i + 1));
                string key = (item.DocumentId ?? "").Length + ":" + item.DocumentId + item.ChunkId;
                scores[key] = scores.TryGetValue(key, out double existing)
                    ? existing + contribution
                    : contribution;
                if (!lookup.ContainsKey(key))
                    lookup[key] = item;
            }
        }
    }
}
