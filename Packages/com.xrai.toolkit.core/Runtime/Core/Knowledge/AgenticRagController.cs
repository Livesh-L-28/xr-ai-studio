using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace XRAI.Toolkit.Runtime.Knowledge
{
    public sealed class AgenticRagResult
    {
        public int RetrievalAttempts;
        public bool SufficientEvidence;
        public List<RankedEvidenceItem> Evidence = new List<RankedEvidenceItem>();
    }

    /// <summary>
    /// Bounded agent-controlled iterative retrieval loop (A-RAG / Agentic RAG, B12).
    /// </summary>
    public static class AgenticRagController
    {
        public static async Task<AgenticRagResult> RetrieveUntilSufficientAsync(
            string initialQuery,
            int maxAttempts,
            Func<string, int, CancellationToken, Task<IReadOnlyList<RankedEvidenceItem>>> retrieveStep,
            int minItemCount = 1,
            CancellationToken cancellationToken = default)
        {
            if (retrieveStep == null) throw new ArgumentNullException(nameof(retrieveStep));
            var result = new AgenticRagResult();
            int limit = Math.Max(1, Math.Min(100, maxAttempts));
            var seen = new HashSet<string>(StringComparer.Ordinal);

            for (int i = 0; i < limit; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                result.RetrievalAttempts++;
                var hits = await retrieveStep(initialQuery, i, cancellationToken).ConfigureAwait(false);
                if (hits != null)
                {
                    foreach (var h in hits)
                        if (h != null && !string.IsNullOrWhiteSpace(h.Content))
                        {
                            string key = (h.DocumentId ?? "").Length + ":" + h.DocumentId + h.ChunkId;
                            if (seen.Add(key)) result.Evidence.Add(h);
                        }
                }
                if (result.Evidence.Count >= Math.Max(1, minItemCount))
                {
                    result.SufficientEvidence = true;
                    break;
                }
            }
            return result;
        }
    }
}
