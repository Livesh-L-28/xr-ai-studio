using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace XRAI.Toolkit.Runtime.Knowledge
{
    [Serializable]
    public sealed class KnowledgeGraphFact
    {
        public string Subject = string.Empty;
        public string Predicate = string.Empty;
        public string Object = string.Empty;
        public string DocumentId = string.Empty;
        public string ChunkId = string.Empty;
        public string SourceTitle = string.Empty;
        public string PageLabel = string.Empty;
    }

    /// <summary>Evidence-bearing graph neighborhood retrieval over explicitly supplied facts.
    /// No model-generated relations or private filtered edges participate in traversal.</summary>
    public sealed class GraphKnowledgeProvider : IKnowledgeProvider
    {
        private readonly KnowledgeGraphFact[] _facts;
        private readonly string _knowledgeBase;
        private readonly int _hops;
        public string ProviderName => "GraphKnowledgeProvider";
        public bool SupportsDirectRetrieval => true;
        public GraphKnowledgeProvider(IEnumerable<KnowledgeGraphFact> facts, string knowledgeBase, int maximumHops = 2)
        {
            _facts = (facts ?? throw new ArgumentNullException(nameof(facts))).ToArray();
            if (_facts.Length > 10000 || _facts.Any(f => f == null || string.IsNullOrWhiteSpace(f.Subject) ||
                string.IsNullOrWhiteSpace(f.Predicate) || string.IsNullOrWhiteSpace(f.Object) ||
                string.IsNullOrWhiteSpace(f.DocumentId) || string.IsNullOrWhiteSpace(f.ChunkId)))
                throw new ArgumentException("Supply at most 10000 complete graph facts with source identities.");
            if (_facts.Any(f => f.Subject.Length > 1024 || f.Predicate.Length > 1024 || f.Object.Length > 4096))
                throw new ArgumentException("Graph fact text exceeds configured limits.");
            _facts = _facts.Select(f => new KnowledgeGraphFact { Subject=f.Subject,Predicate=f.Predicate,Object=f.Object,
                DocumentId=f.DocumentId,ChunkId=f.ChunkId,SourceTitle=f.SourceTitle,PageLabel=f.PageLabel }).ToArray();
            _knowledgeBase = knowledgeBase ?? string.Empty;
            _hops = Math.Max(1, Math.Min(4, maximumHops));
        }
        public static GraphKnowledgeProvider FromJsonFile(string path, string knowledgeBase, int maximumHops = 2)
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length > 8 * 1024 * 1024) throw new InvalidDataException("Graph file is missing or exceeds 8 MiB.");
            var facts = JsonConvert.DeserializeObject<List<KnowledgeGraphFact>>(File.ReadAllText(path),
                new JsonSerializerSettings { MaxDepth=16,TypeNameHandling=TypeNameHandling.None });
            return new GraphKnowledgeProvider(facts, knowledgeBase, maximumHops);
        }
        private KnowledgeEvidence Evidence(KnowledgeGraphFact fact) => new KnowledgeEvidence {
            DocumentId=fact.DocumentId,ChunkId=fact.ChunkId,SourceTitle=fact.SourceTitle,PageLabel=fact.PageLabel,
            Content=fact.Subject+" --"+fact.Predicate+"--> "+fact.Object,Provenance=_knowledgeBase };
        public Task<KnowledgeRetrievalResult> RetrieveAsync(KnowledgeQuery query, CancellationToken ct)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            ct.ThrowIfCancellationRequested();
            var result = new KnowledgeRetrievalResult { QueryId=query.QueryId,Status=KnowledgeRetrievalStatus.Empty };
            if (!string.IsNullOrWhiteSpace(query.KnowledgeBaseId) && query.KnowledgeBaseId != _knowledgeBase)
                return Task.FromResult(result);
            var allowed = _facts.Where(f => ConfiguredKnowledgeProvider.MatchesFilters(Evidence(f),query.Filters)).ToArray();
            var entities = allowed.SelectMany(f => new[] {f.Subject,f.Object}).Distinct(StringComparer.OrdinalIgnoreCase);
            string text = query.QueryText ?? string.Empty;
            var frontier = new HashSet<string>(entities.Where(entity => text.IndexOf(entity,StringComparison.OrdinalIgnoreCase)>=0),StringComparer.OrdinalIgnoreCase);
            var visited = new HashSet<string>(frontier,StringComparer.OrdinalIgnoreCase);
            var selected = new HashSet<int>();
            for (int hop=0;hop<_hops && frontier.Count>0;hop++)
            {
                var next = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int index=0;index<allowed.Length;index++)
                {
                    ct.ThrowIfCancellationRequested();
                    var fact=allowed[index];
                    if (!frontier.Contains(fact.Subject) && !frontier.Contains(fact.Object)) continue;
                    if (selected.Add(index))
                    {
                        var item=Evidence(fact);
                        item.RelevanceScore=1f/(hop+1);
                        result.Evidence.Add(item);
                    }
                    if (visited.Add(fact.Subject)) next.Add(fact.Subject);
                    if (visited.Add(fact.Object)) next.Add(fact.Object);
                }
                frontier=next;
            }
            result.Evidence=result.Evidence.Take(Math.Max(1,Math.Min(100,query.TopK))).ToList();
            result.Status=result.Evidence.Count>0 ? KnowledgeRetrievalStatus.Succeeded : KnowledgeRetrievalStatus.Empty;
            return Task.FromResult(result);
        }
    }
}
