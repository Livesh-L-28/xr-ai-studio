using System;
using System.Collections.Generic;

namespace XRAI.Toolkit.Runtime.Providers
{
    /// <summary>
    /// In-memory prompt prefix cache with TTL for supported LLM/workflow calls (A15).
    /// </summary>
    public sealed class PromptPrefixCache
    {
        private readonly object _lock = new object();
        private readonly Dictionary<string, (string Value, DateTime ExpiresUtc)> _entries =
            new Dictionary<string, (string, DateTime)>(StringComparer.Ordinal);

        public void Set(string key, string value, TimeSpan ttl)
        {
            if (string.IsNullOrWhiteSpace(key)) return;
            lock (_lock) { _entries[key] = (value ?? string.Empty, DateTime.UtcNow.Add(ttl)); }
        }

        public bool TryGet(string key, out string value, DateTime? nowUtc = null)
        {
            value = null;
            if (string.IsNullOrWhiteSpace(key)) return false;
            DateTime now = nowUtc ?? DateTime.UtcNow;
            lock (_lock)
            {
                if (_entries.TryGetValue(key, out var e) && now <= e.ExpiresUtc)
                {
                    value = e.Value;
                    return true;
                }
                _entries.Remove(key);
                return false;
            }
        }
    }
}
