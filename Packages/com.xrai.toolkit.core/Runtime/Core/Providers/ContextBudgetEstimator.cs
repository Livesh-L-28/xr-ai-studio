using System;
using System.Collections.Generic;
using System.Text;

namespace XRAI.Toolkit.Runtime.Providers
{
    public sealed class ContextBudgetReport
    {
        public int EstimatedPromptTokens;
        public int ReservedOutputTokens;
        public bool EvidenceTruncated;
        public bool HistoryTruncated;
        public bool ContextTruncated;
    }

    /// <summary>
    /// Deterministic character/token estimator (~4 chars/token) that reserves output tokens,
    /// preserves trusted system instructions, and reports explicit truncation diagnostics.
    /// </summary>
    public static class ContextBudgetEstimator
    {
        public static int EstimateTokens(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            return Math.Max(1, (text.Length + 3) / 4);
        }

        public static string FitWithinBudget(
            string systemPrompt,
            string question,
            ref string history,
            ref string evidence,
            ref string sceneContext,
            int contextWindowTokens,
            int maxOutputTokens,
            out ContextBudgetReport report)
        {
            report = new ContextBudgetReport { ReservedOutputTokens = Math.Max(64, maxOutputTokens) };
            int available = Math.Max(256, contextWindowTokens - report.ReservedOutputTokens);

            int fixedTokens = EstimateTokens(systemPrompt) + EstimateTokens(question);
            int remaining = Math.Max(0, available - fixedTokens);

            int evBudget = (int)(remaining * 0.45f);
            int ctxBudget = (int)(remaining * 0.30f);
            int histBudget = Math.Max(0, remaining - evBudget - ctxBudget);

            evidence = TrimToTokens(evidence, evBudget, out report.EvidenceTruncated);
            sceneContext = TrimToTokens(sceneContext, ctxBudget, out report.ContextTruncated);
            history = TrimToTokens(history, histBudget, out report.HistoryTruncated);

            report.EstimatedPromptTokens = fixedTokens + EstimateTokens(evidence) + EstimateTokens(sceneContext) + EstimateTokens(history);
            return $"PromptTokens~{report.EstimatedPromptTokens}/{available} (ReservedOut={report.ReservedOutputTokens})";
        }

        private static string TrimToTokens(string text, int maxTokens, out bool truncated)
        {
            truncated = false;
            if (string.IsNullOrEmpty(text)) return string.Empty;
            int maxChars = Math.Max(0, maxTokens * 4);
            if (text.Length <= maxChars) return text;
            truncated = true;
            return maxChars <= 16 ? string.Empty : text.Substring(0, maxChars - 14) + "\n...[truncated]";
        }
    }
}
