using System;
using System.Collections.Generic;
using System.Linq;
using XRAI.Toolkit.Runtime.Contracts;

namespace XRAI.Toolkit.Runtime.Knowledge
{
    public sealed class CitationValidationReport
    {
        public bool EvidenceRetrieved { get; }
        public bool CitationStructureValid { get; }
        public bool CitationsResolveToEvidence { get; }
        public bool BackendReportedVerified { get; }
        public bool IndependentlyVerifiedSupport { get; }
        public bool HasDuplicateCitations { get; }
        public bool HasUnresolvedCitations { get; }
        public IReadOnlyList<CitationMetadata> Citations { get; }
        public IReadOnlyList<string> Issues { get; }

        public CitationValidationReport(
            bool evidenceRetrieved,
            bool citationStructureValid,
            bool citationsResolveToEvidence,
            bool backendReportedVerified,
            bool hasDuplicateCitations,
            bool hasUnresolvedCitations,
            IReadOnlyList<CitationMetadata> citations,
            IReadOnlyList<string> issues)
        {
            EvidenceRetrieved = evidenceRetrieved;
            CitationStructureValid = citationStructureValid;
            CitationsResolveToEvidence = citationsResolveToEvidence;
            BackendReportedVerified = backendReportedVerified;
            IndependentlyVerifiedSupport = false; // Citation presence never proves factual groundedness alone.
            HasDuplicateCitations = hasDuplicateCitations;
            HasUnresolvedCitations = hasUnresolvedCitations;
            Citations = citations;
            Issues = issues;
        }
    }

    public static class KnowledgeCitationValidator
    {
        public static CitationValidationReport Validate(AiQueryResponse response, KnowledgeRetrievalResult retrievalResult)
        {
            var issues = new List<string>();
            var metadataList = new List<CitationMetadata>();
            var seenChunkIds = new HashSet<string>(StringComparer.Ordinal);
            bool hasDuplicates = false;
            bool hasUnresolved = false;
            bool structureValid = true;

            bool evidenceRetrieved = retrievalResult != null
                && retrievalResult.Supported
                && retrievalResult.Evidence != null
                && retrievalResult.Evidence.Count > 0;

            var evidenceByChunk = new Dictionary<string, KnowledgeEvidence>(StringComparer.Ordinal);
            if (evidenceRetrieved)
            {
                foreach (KnowledgeEvidence ev in retrievalResult.Evidence)
                {
                    if (ev != null && !string.IsNullOrWhiteSpace(ev.ChunkId))
                    {
                        evidenceByChunk[ev.ChunkId] = ev;
                    }
                }
            }

            List<AiCitation> citations = response?.Citations ?? new List<AiCitation>();
            if (citations.Count == 0)
            {
                structureValid = false;
                issues.Add("No citations provided.");
            }

            for (int i = 0; i < citations.Count; i++)
            {
                AiCitation c = citations[i];
                if (c == null || string.IsNullOrWhiteSpace(c.ChunkId))
                {
                    structureValid = false;
                    issues.Add($"Citation at index {i} is missing chunk_id.");
                    continue;
                }

                bool isDup = !seenChunkIds.Add(c.ChunkId);
                if (isDup)
                {
                    hasDuplicates = true;
                    issues.Add($"Duplicate citation chunk_id '{c.ChunkId}'.");
                }

                bool resolves = evidenceRetrieved && evidenceByChunk.ContainsKey(c.ChunkId);
                if (evidenceRetrieved && !resolves)
                {
                    hasUnresolved = true;
                    issues.Add($"Citation chunk_id '{c.ChunkId}' does not resolve to retrieved evidence.");
                }

                string docId = resolves ? evidenceByChunk[c.ChunkId].DocumentId : (c.SourceId ?? string.Empty);
                metadataList.Add(new CitationMetadata(c.ChunkId, docId, c.SectionTitle ?? string.Empty, c.PageLabel ?? string.Empty, resolves, isDup));
            }

            bool allResolve = citations.Count > 0 && (!evidenceRetrieved || !hasUnresolved);
            bool backendVerified = response != null
                && response.BackendVerified
                && string.Equals(response.VerificationStatus, "verified", StringComparison.OrdinalIgnoreCase);

            return new CitationValidationReport(
                evidenceRetrieved,
                structureValid,
                allResolve,
                backendVerified,
                hasDuplicates,
                hasUnresolved,
                metadataList,
                issues);
        }
    }
}
