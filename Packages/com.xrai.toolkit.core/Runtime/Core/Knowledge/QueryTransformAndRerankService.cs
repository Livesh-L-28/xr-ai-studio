using System;
using System.Collections.Generic;
using System.Linq;

namespace XRAI.Toolkit.Runtime.Knowledge
{
    /// <summary>
    /// Provides deterministic query expansion, lexical cross-score reranking,
    /// and character-budget context compression for RAG pipelines.
    /// </summary>
    public static class QueryTransformAndRerankService
    {
        private static readonly HashSet<string> StopWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "the", "a", "an", "is", "are", "was", "were", "in", "on", "at", "to", "for", "of", "and", "or", "what", "how", "why"
        };

        public static IReadOnlyList<string> ExtractQueryTerms(string query)
        {
            if (string.IsNullOrWhiteSpace(query)) return Array.Empty<string>();
            return query
                .Split(new[] { ' ', '\t', '\r', '\n', ',', '.', '?', '!', ':', ';', '(', ')' }, StringSplitOptions.RemoveEmptyEntries)
                .Where(t => t.Length > 1 && !StopWords.Contains(t))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public static IReadOnlyList<RankedEvidenceItem> RerankByTermOverlap(
            string query,
            IReadOnlyList<RankedEvidenceItem> candidates,
            int topK = 5)
        {
            if (candidates == null || candidates.Count == 0) return Array.Empty<RankedEvidenceItem>();
            var terms = ExtractQueryTerms(query);
            if (terms.Count == 0) return candidates.Take(Math.Max(1, topK)).ToList();

            return candidates
                .Where(c => c != null && !string.IsNullOrWhiteSpace(c.Content))
                .Select(c =>
                {
                    int hits = terms.Count(t => c.Content.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0);
                    double overlap = (double)hits / terms.Count;
                    return new RankedEvidenceItem
                    {
                        DocumentId = c.DocumentId,
                        ChunkId = c.ChunkId,
                        Content = c.Content,
                        Score = (c.Score * 0.5) + (overlap * 0.5),
                        Metadata = new Dictionary<string, string>(c.Metadata ?? new Dictionary<string, string>()),
                        Source = "reranked"
                    };
                })
                .OrderByDescending(c => c.Score)
                .Take(Math.Max(1, topK))
                .ToList();
        }

        public static string CompressContext(IReadOnlyList<RankedEvidenceItem> items, int maxChars = 1800)
        {
            if (items == null || items.Count == 0 || maxChars <= 0) return string.Empty;
            var sb = new System.Text.StringBuilder();
            foreach (var item in items)
            {
                if (item == null || string.IsNullOrWhiteSpace(item.Content)) continue;
                string line = $"[{item.DocumentId}:{item.ChunkId}] {item.Content.Trim()}";
                if (sb.Length + line.Length + 1 > maxChars)
                {
                    int remaining = maxChars - sb.Length;
                    if (remaining > 16) sb.Append(line.Substring(0, remaining));
                    break;
                }
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(line);
            }
            return sb.ToString();
        }
    }
}
