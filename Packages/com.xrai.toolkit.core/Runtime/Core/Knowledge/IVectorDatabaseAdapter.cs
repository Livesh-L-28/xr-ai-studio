using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace XRAI.Toolkit.Runtime.Knowledge
{
    public sealed class VectorUpsertRecord
    {
        public string Id = string.Empty;
        public string Content = string.Empty;
        public float[] Vector = Array.Empty<float>();
        public Dictionary<string, string> Metadata = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Adapter interface for external vector databases (FAISS, Chroma, Qdrant, pgvector) (B06).
    /// </summary>
    public interface IManagedVectorDatabaseAdapter : IVectorDatabaseAdapter
    {
        Task<IReadOnlyList<RankedEvidenceItem>> QueryFilteredAsync(string collection, float[] queryVector, int topK,
            IReadOnlyDictionary<string, string> filters, CancellationToken cancellationToken = default);
        Task<int> DeleteDocumentAsync(string collection, string documentId, CancellationToken cancellationToken = default);
        Task<bool> DeleteCollectionAsync(string collection, CancellationToken cancellationToken = default);
    }

    public interface IVectorDatabaseAdapter
    {
        string AdapterName { get; }
        Task UpsertAsync(string collection, IReadOnlyList<VectorUpsertRecord> records, CancellationToken cancellationToken = default);
        Task<IReadOnlyList<RankedEvidenceItem>> QueryAsync(string collection, float[] queryVector, int topK, CancellationToken cancellationToken = default);
    }
}
