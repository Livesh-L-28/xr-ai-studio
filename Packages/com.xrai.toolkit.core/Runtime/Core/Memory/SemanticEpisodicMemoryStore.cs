using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace XRAI.Toolkit.Runtime.Memory
{
    [Serializable]
    public sealed class SemanticMemoryEntry
    {
        public string EntryId = Guid.NewGuid().ToString("N");
        public string SessionId = string.Empty;
        public string Content = string.Empty;
        public float[] Embedding = Array.Empty<float>();
        public DateTime CreatedUtc = DateTime.UtcNow;
    }

    [Serializable]
    public sealed class EpisodicMemoryEvent
    {
        public string EventId = Guid.NewGuid().ToString("N");
        public string SessionId = string.Empty;
        public string Category = "interaction";
        public string Summary = string.Empty;
        public DateTime TimestampUtc = DateTime.UtcNow;
    }

    /// <summary>
    /// Session-isolated semantic (cosine vector search) and episodic (chronological event log)
    /// memory store with configurable retention limits and JSON export.
    /// </summary>
    public sealed class SemanticEpisodicMemoryStore
    {
        private readonly object _lock = new object();
        private readonly List<SemanticMemoryEntry> _semantic = new List<SemanticMemoryEntry>();
        private readonly List<EpisodicMemoryEvent> _episodic = new List<EpisodicMemoryEvent>();

        public int MaxEntriesPerSession { get; set; } = 200;

        public void AddSemantic(string sessionId, string content, float[] embedding)
        {
            if (string.IsNullOrWhiteSpace(sessionId) || string.IsNullOrWhiteSpace(content)) return;
            lock (_lock)
            {
                _semantic.Add(new SemanticMemoryEntry
                {
                    SessionId = sessionId,
                    Content = content,
                    Embedding = embedding ?? Array.Empty<float>(),
                    CreatedUtc = DateTime.UtcNow
                });
                TrimSession(_semantic, e => e.SessionId);
            }
        }

        public IReadOnlyList<SemanticMemoryEntry> SearchSemantic(string sessionId, float[] queryEmbedding, int topK = 5, float minSimilarity = 0.0f)
        {
            if (string.IsNullOrWhiteSpace(sessionId) || queryEmbedding == null || queryEmbedding.Length == 0)
                return Array.Empty<SemanticMemoryEntry>();

            lock (_lock)
            {
                return _semantic
                    .Where(e => string.Equals(e.SessionId, sessionId, StringComparison.Ordinal) &&
                                e.Embedding != null && e.Embedding.Length == queryEmbedding.Length)
                    .Select(e => new { Entry = e, Score = CosineSimilarity(queryEmbedding, e.Embedding) })
                    .Where(x => x.Score >= minSimilarity)
                    .OrderByDescending(x => x.Score)
                    .Take(Math.Max(1, topK))
                    .Select(x => x.Entry)
                    .ToList();
            }
        }

        public void AddEpisode(string sessionId, string category, string summary)
        {
            if (string.IsNullOrWhiteSpace(sessionId) || string.IsNullOrWhiteSpace(summary)) return;
            lock (_lock)
            {
                _episodic.Add(new EpisodicMemoryEvent
                {
                    SessionId = sessionId,
                    Category = category ?? "interaction",
                    Summary = summary,
                    TimestampUtc = DateTime.UtcNow
                });
                TrimSession(_episodic, e => e.SessionId);
            }
        }

        public IReadOnlyList<EpisodicMemoryEvent> GetEpisodes(string sessionId, int maxCount = 20)
        {
            if (string.IsNullOrWhiteSpace(sessionId)) return Array.Empty<EpisodicMemoryEvent>();
            lock (_lock)
            {
                return _episodic
                    .Where(e => string.Equals(e.SessionId, sessionId, StringComparison.Ordinal))
                    .OrderByDescending(e => e.TimestampUtc)
                    .Take(Math.Max(1, maxCount))
                    .ToList();
            }
        }

        public string ExportSessionJson(string sessionId)
        {
            lock (_lock)
            {
                var payload = new
                {
                    sessionId,
                    semantic = _semantic.Where(e => string.Equals(e.SessionId, sessionId, StringComparison.Ordinal)).ToList(),
                    episodic = _episodic.Where(e => string.Equals(e.SessionId, sessionId, StringComparison.Ordinal)).ToList()
                };
                return JsonConvert.SerializeObject(payload, Formatting.Indented);
            }
        }

        private void TrimSession<T>(List<T> list, Func<T, string> getSession)
        {
            int limit = Math.Max(1, MaxEntriesPerSession);
            var groups = list.GroupBy(getSession).ToList();
            foreach (var g in groups)
            {
                int excess = g.Count() - limit;
                if (excess <= 0) continue;
                foreach (var old in g.Take(excess).ToList())
                    list.Remove(old);
            }
        }

        public static float CosineSimilarity(float[] a, float[] b)
        {
            if (a == null || b == null || a.Length != b.Length || a.Length == 0) return 0f;
            double dot = 0, magA = 0, magB = 0;
            for (int i = 0; i < a.Length; i++)
            {
                dot += a[i] * b[i];
                magA += a[i] * a[i];
                magB += b[i] * b[i];
            }
            if (magA <= 0 || magB <= 0) return 0f;
            return (float)(dot / (Math.Sqrt(magA) * Math.Sqrt(magB)));
        }
    }
}
