using System;
using System.Collections.Generic;
using System.Linq;

namespace XRAI.Toolkit.Runtime.Evaluation
{
    public sealed class LatencyStats
    {
        public int Count;
        public double MinMs;
        public double MaxMs;
        public double MeanMs;
        public double P95Ms;
    }

    /// <summary>
    /// Lightweight latency/throughput statistics calculator for LLMOps monitoring (J08).
    /// </summary>
    public static class LatencyStatsCalculator
    {
        public static LatencyStats Compute(IReadOnlyList<double> samplesMs)
        {
            if (samplesMs == null || samplesMs.Count == 0)
                return new LatencyStats();

            var sorted = samplesMs.OrderBy(x => x).ToList();
            int p95Idx = (int)Math.Ceiling(0.95 * sorted.Count) - 1;
            p95Idx = Math.Clamp(p95Idx, 0, sorted.Count - 1);

            return new LatencyStats
            {
                Count = sorted.Count,
                MinMs = sorted[0],
                MaxMs = sorted[sorted.Count - 1],
                MeanMs = sorted.Average(),
                P95Ms = sorted[p95Idx]
            };
        }
    }
}
