using System;
using System.Collections.Generic;

namespace XRAI.Toolkit.Runtime.Evaluation
{
    public sealed class ToolCorrectnessReport
    {
        public int TotalCases;
        public int ExactMatches;
        public double Accuracy => TotalCases == 0 ? 0.0 : (double)ExactMatches / TotalCases;
    }

    /// <summary>
    /// Evaluates whether an agent or LLM selected the expected registered tool IDs (J05).
    /// </summary>
    public static class ToolCorrectnessEvaluator
    {
        public static ToolCorrectnessReport Evaluate(IReadOnlyList<(string ExpectedToolId, string ActualToolId)> cases)
        {
            var report = new ToolCorrectnessReport();
            if (cases == null) return report;
            foreach (var c in cases)
            {
                report.TotalCases++;
                if (string.Equals(c.ExpectedToolId, c.ActualToolId, StringComparison.OrdinalIgnoreCase))
                    report.ExactMatches++;
            }
            return report;
        }
    }
}
