using System;
using System.Collections.Generic;

namespace XRAI.Toolkit.Runtime.Providers
{
    [Serializable]
    public sealed class TokenUsageRecord
    {
        public string RequestId = string.Empty;
        public string ProviderId = string.Empty;
        public string Model = string.Empty;
        public int PromptTokens;
        public int CompletionTokens;
        public int TotalTokens => PromptTokens + CompletionTokens;
        public double EstimatedCostUsd;
        public double LatencyMs;
        public double? ModelLoadDurationMs;
        public double? PromptEvaluationDurationMs;
        public double? GenerationDurationMs;
        public DateTime TimestampUtc = DateTime.UtcNow;
    }

    [Serializable]
    public sealed class ModelCostRate
    {
        public string ModelPrefix = string.Empty;
        public double InputPer1MTokensUsd;
        public double OutputPer1MTokensUsd;
    }

    /// <summary>
    /// Tracks prompt/completion token usage, estimated costs, and optional hard budget limits.
    /// Does not invent costs for unknown or local models (defaults to 0.00 USD).
    /// </summary>
    public sealed class TokenUsageAndCostTracker
    {
        private readonly object _lock = new object();
        private readonly List<TokenUsageRecord> _records = new List<TokenUsageRecord>();
        private readonly List<ModelCostRate> _rates = new List<ModelCostRate>();

        public double MaxBudgetUsd { get; set; } = 0.0; // 0 = unlimited
        public int MaxTotalTokens { get; set; } = 0;    // 0 = unlimited

        public void SetRate(string modelPrefix, double inputPer1MUsd, double outputPer1MUsd)
        {
            if (string.IsNullOrWhiteSpace(modelPrefix)) return;
            lock (_lock)
            {
                _rates.RemoveAll(r => string.Equals(r.ModelPrefix, modelPrefix, StringComparison.OrdinalIgnoreCase));
                _rates.Add(new ModelCostRate
                {
                    ModelPrefix = modelPrefix.Trim(),
                    InputPer1MTokensUsd = inputPer1MUsd,
                    OutputPer1MTokensUsd = outputPer1MUsd
                });
            }
        }

        public TokenUsageRecord Record(string requestId, string providerId, string model, int promptTokens, int completionTokens, double latencyMs,
            double? modelLoadDurationMs = null, double? promptEvaluationDurationMs = null, double? generationDurationMs = null)
        {
            double cost = EstimateCost(model, promptTokens, completionTokens);
            var rec = new TokenUsageRecord
            {
                RequestId = requestId ?? string.Empty,
                ProviderId = providerId ?? string.Empty,
                Model = model ?? string.Empty,
                PromptTokens = Math.Max(0, promptTokens),
                CompletionTokens = Math.Max(0, completionTokens),
                EstimatedCostUsd = cost,
                LatencyMs = Math.Max(0, latencyMs),
                ModelLoadDurationMs = modelLoadDurationMs,
                PromptEvaluationDurationMs = promptEvaluationDurationMs,
                GenerationDurationMs = generationDurationMs,
                TimestampUtc = DateTime.UtcNow
            };
            lock (_lock) { _records.Add(rec); }
            return rec;
        }

        public bool IsWithinBudget()
        {
            lock (_lock)
            {
                if (MaxBudgetUsd > 0 && GetTotalCostUsdLocked() > MaxBudgetUsd) return false;
                if (MaxTotalTokens > 0 && GetTotalTokensLocked() > MaxTotalTokens) return false;
                return true;
            }
        }

        public int GetTotalTokens() { lock (_lock) { return GetTotalTokensLocked(); } }
        public double GetTotalCostUsd() { lock (_lock) { return GetTotalCostUsdLocked(); } }
        public IReadOnlyList<TokenUsageRecord> GetRecords() { lock (_lock) { return new List<TokenUsageRecord>(_records); } }

        private int GetTotalTokensLocked()
        {
            int total = 0;
            foreach (var r in _records) total += r.TotalTokens;
            return total;
        }

        private double GetTotalCostUsdLocked()
        {
            double total = 0;
            foreach (var r in _records) total += r.EstimatedCostUsd;
            return total;
        }

        private double EstimateCost(string model, int promptTokens, int completionTokens)
        {
            if (string.IsNullOrWhiteSpace(model)) return 0.0;
            lock (_lock)
            {
                foreach (var r in _rates)
                {
                    if (model.StartsWith(r.ModelPrefix, StringComparison.OrdinalIgnoreCase))
                    {
                        return (promptTokens / 1_000_000.0) * r.InputPer1MTokensUsd
                             + (completionTokens / 1_000_000.0) * r.OutputPer1MTokensUsd;
                    }
                }
            }
            return 0.0;
        }
    }
}
