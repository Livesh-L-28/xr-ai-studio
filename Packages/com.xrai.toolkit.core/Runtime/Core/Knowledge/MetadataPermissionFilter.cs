using System;
using System.Collections.Generic;
using System.Linq;

namespace XRAI.Toolkit.Runtime.Knowledge
{
    /// <summary>
    /// Enforces metadata and role/permission filtering over RAG candidates (B11).
    /// </summary>
    public static class MetadataPermissionFilter
    {
        public static IReadOnlyList<RankedEvidenceItem> FilterByAllowedDocuments(
            IReadOnlyList<RankedEvidenceItem> items,
            ISet<string> allowedDocumentIds)
        {
            if (items == null || items.Count == 0) return Array.Empty<RankedEvidenceItem>();
            if (allowedDocumentIds == null || allowedDocumentIds.Count == 0) return Array.Empty<RankedEvidenceItem>();
            return items
                .Where(i => i != null && allowedDocumentIds.Contains(i.DocumentId))
                .ToList();
        }
    }
}
