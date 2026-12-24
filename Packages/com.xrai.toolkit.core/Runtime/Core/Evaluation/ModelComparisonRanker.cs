using System;
using System.Collections.Generic;

namespace XRAI.Toolkit.Runtime.Evaluation
{
    public sealed class ModelComparisonEntry
    {
        public string ModelName = string.Empty;
        public double PassRate;
        public double MeanLatencyMs;
        public double TotalCostUsd;
    }

    /// <summary>
    /// Ranks model candidates by pass rate (descending), then latency (ascending) (J03).
    /// </summary>
    public static class ModelComparisonRanker
    {
        public static IReadOnlyList<ModelComparisonEntry> Rank(IEnumerable<ModelComparisonEntry> entries)
        {
            var list = new List<ModelComparisonEntry>();
            if (entries != null)
            {
                foreach (var e in entries)
                    if (e != null) list.Add(e);
            }
            list.Sort((a, b) =>
            {
                int byPass = b.PassRate.CompareTo(a.PassRate);
                if (byPass != 0) return byPass;
                return a.MeanLatencyMs.CompareTo(b.MeanLatencyMs);
            });
            return list;
        }
    }
}
