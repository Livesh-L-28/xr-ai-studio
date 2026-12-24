using System;
using System.Collections.Generic;

namespace XRAI.Toolkit.Runtime.Context
{
    /// <summary>
    /// Progressive adaptive hint provider based on learner attempt count (F08).
    /// </summary>
    public sealed class AdaptiveHintProvider
    {
        private readonly List<string> _hints = new List<string>();

        public AdaptiveHintProvider(IEnumerable<string> hints)
        {
            if (hints != null)
            {
                foreach (var h in hints)
                    if (!string.IsNullOrWhiteSpace(h)) _hints.Add(h.Trim());
            }
        }

        public string GetHintForAttempt(int attemptIndex)
        {
            if (_hints.Count == 0) return string.Empty;
            int idx = Math.Clamp(attemptIndex, 0, _hints.Count - 1);
            return _hints[idx];
        }
    }
}
