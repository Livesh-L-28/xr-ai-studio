using System;
using System.Collections.Generic;
using System.Linq;

namespace XRAI.Toolkit.Runtime.Knowledge
{
    public sealed class RetrievalMetrics
    {
        public double RecallAtK;
        public double PrecisionAtK;
    }

    /// <summary>
    /// Computes deterministic Recall@K and Precision@K for RAG retrieval evaluation (B16).
    /// </summary>
    public static class RetrievalMetricsCalculator
    {
        public static RetrievalMetrics Compute(IReadOnlyList<string> retrievedIds, ISet<string> relevantIds, int k)
        {
            if (retrievedIds == null || relevantIds == null || relevantIds.Count == 0 || k <= 0)
                return new RetrievalMetrics();

            var topK = retrievedIds.Take(k).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            int hits = topK.Count(id => relevantIds.Contains(id));
            return new RetrievalMetrics
            {
                RecallAtK = (double)hits / relevantIds.Count,
                PrecisionAtK = topK.Count == 0 ? 0.0 : (double)hits / topK.Count
            };
        }
    }
}
