using System;
using System.Collections.Generic;
using System.Linq;

namespace XRAI.Toolkit.Runtime.Safety
{
    /// <summary>
    /// Enforces privacy retention TTLs on timestamped memory and audit records (I12).
    /// </summary>
    public static class DataRetentionPolicy
    {
        public static int PruneExpired<T>(List<T> items, Func<T, DateTime> timestampSelector, TimeSpan maxAge, DateTime? nowUtc = null)
        {
            if (items == null || timestampSelector == null) return 0;
            DateTime cutoff = (nowUtc ?? DateTime.UtcNow) - maxAge;
            int before = items.Count;
            items.RemoveAll(item => timestampSelector(item) < cutoff);
            return before - items.Count;
        }
    }
}
