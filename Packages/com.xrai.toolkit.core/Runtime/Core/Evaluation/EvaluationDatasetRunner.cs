using System;
using System.Collections.Generic;
using System.Linq;

namespace XRAI.Toolkit.Runtime.Evaluation
{
    [Serializable]
    public sealed class EvalDatasetCase
    {
        public string CaseId = string.Empty;
        public string Input = string.Empty;
        public string ExpectedSubstring = string.Empty;
    }

    public sealed class EvalCaseOutcome
    {
        public string CaseId = string.Empty;
        public bool Passed;
        public string ActualOutput = string.Empty;
    }

    public sealed class EvalDatasetSummary
    {
        public string DatasetName = string.Empty;
        public string VariantName = string.Empty;
        public int Total;
        public int Passed;
        public List<EvalCaseOutcome> Outcomes = new List<EvalCaseOutcome>();
    }

    /// <summary>
    /// Deterministic evaluation dataset runner for comparing prompt/model variants.
    /// </summary>
    public static class EvaluationDatasetRunner
    {
        public static EvalDatasetSummary Evaluate(
            string datasetName,
            string variantName,
            IReadOnlyList<EvalDatasetCase> cases,
            Func<string, string> predictor)
        {
            var summary = new EvalDatasetSummary
            {
                DatasetName = datasetName ?? string.Empty,
                VariantName = variantName ?? string.Empty
            };
            if (cases == null || predictor == null) return summary;

            foreach (var c in cases)
            {
                if (c == null) continue;
                string actual = predictor(c.Input ?? string.Empty) ?? string.Empty;
                bool ok = string.IsNullOrEmpty(c.ExpectedSubstring) ||
                          actual.IndexOf(c.ExpectedSubstring, StringComparison.OrdinalIgnoreCase) >= 0;
                summary.Total++;
                if (ok) summary.Passed++;
                summary.Outcomes.Add(new EvalCaseOutcome
                {
                    CaseId = c.CaseId,
                    Passed = ok,
                    ActualOutput = actual
                });
            }
            return summary;
        }
    }
}
