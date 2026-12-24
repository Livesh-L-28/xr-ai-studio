using System;
using System.Collections.Generic;
using System.Linq;

namespace XRAI.Toolkit.Runtime.Knowledge
{
    [Serializable]
    public sealed class EntityRelationTriple
    {
        public string Subject = string.Empty;
        public string Predicate = string.Empty;
        public string Object = string.Empty;
    }

    /// <summary>
    /// Lightweight in-memory Graph RAG triple index supporting entity lookup and 1-hop/2-hop neighborhood retrieval (B13).
    /// </summary>
    public sealed class EntityGraphRagIndex
    {
        private readonly List<EntityRelationTriple> _triples = new List<EntityRelationTriple>();

        public void AddTriple(string subject, string predicate, string obj)
        {
            if (string.IsNullOrWhiteSpace(subject) || string.IsNullOrWhiteSpace(predicate) || string.IsNullOrWhiteSpace(obj))
                return;
            _triples.Add(new EntityRelationTriple
            {
                Subject = subject.Trim(),
                Predicate = predicate.Trim(),
                Object = obj.Trim()
            });
        }

        public IReadOnlyList<EntityRelationTriple> QueryNeighborhood(string entity, int maxHops = 1)
        {
            if (string.IsNullOrWhiteSpace(entity)) return Array.Empty<EntityRelationTriple>();
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { entity.Trim() };
            var frontier = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { entity.Trim() };
            var results = new List<EntityRelationTriple>();

            for (int hop = 0; hop < Math.Max(1, maxHops); hop++)
            {
                var nextFrontier = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var t in _triples)
                {
                    bool hitS = frontier.Contains(t.Subject);
                    bool hitO = frontier.Contains(t.Object);
                    if ((hitS || hitO) && !results.Contains(t))
                    {
                        results.Add(t);
                        if (hitS && visited.Add(t.Object)) nextFrontier.Add(t.Object);
                        if (hitO && visited.Add(t.Subject)) nextFrontier.Add(t.Subject);
                    }
                }
                frontier = nextFrontier;
                if (frontier.Count == 0) break;
            }
            return results;
        }
    }
}
