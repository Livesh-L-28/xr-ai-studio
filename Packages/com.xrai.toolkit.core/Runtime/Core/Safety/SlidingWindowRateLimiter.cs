using System;
using System.Collections.Generic;

namespace XRAI.Toolkit.Runtime.Safety
{
    /// <summary>
    /// Sliding-window per-key rate limiter for LLM, tool, and external API invocations (I07).
    /// </summary>
    public sealed class SlidingWindowRateLimiter
    {
        private readonly object _lock = new object();
        private readonly Dictionary<string, Queue<DateTime>> _events = new Dictionary<string, Queue<DateTime>>(StringComparer.Ordinal);

        public int MaxRequests { get; set; } = 30;
        public TimeSpan Window { get; set; } = TimeSpan.FromMinutes(1);

        public bool TryAcquire(string key, DateTime? nowUtc = null)
        {
            string k = string.IsNullOrWhiteSpace(key) ? "default" : key;
            DateTime now = nowUtc ?? DateTime.UtcNow;
            DateTime cutoff = now - Window;

            lock (_lock)
            {
                if (!_events.TryGetValue(k, out var q))
                {
                    q = new Queue<DateTime>();
                    _events[k] = q;
                }
                while (q.Count > 0 && q.Peek() < cutoff)
                    q.Dequeue();

                if (q.Count >= Math.Max(1, MaxRequests))
                    return false;

                q.Enqueue(now);
                return true;
            }
        }
    }
}
