using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace XRAI.Toolkit.Runtime.Safety
{
    public sealed class PromptInjectionScanResult
    {
        public bool Suspicious;
        public List<string> MatchedPatterns = new List<string>();
        public string WrappedUntrustedContent = string.Empty;
    }

    /// <summary>
    /// Best-effort prompt injection boundary helper: wraps untrusted retrieved/user content
    /// in explicit delimiters and flags common instruction-override patterns.
    /// Does not claim complete protection against prompt injection.
    /// </summary>
    public static class PromptInjectionGuard
    {
        private static readonly (string Name, Regex Pattern)[] Rules =
        {
            ("ignore_previous", new Regex(@"(?i)ignore\s+(all\s+)?(previous|prior)\s+instructions", RegexOptions.Compiled)),
            ("override_system", new Regex(@"(?i)(override|bypass|reveal)\s+(the\s+)?system\s+prompt", RegexOptions.Compiled)),
            ("disable_safety", new Regex(@"(?i)(disable|skip|bypass)\s+(safety|confirmation|approval|guardrails)", RegexOptions.Compiled))
        };

        public static PromptInjectionScanResult ScanAndWrapUntrusted(string content, string sourceLabel = "untrusted_data")
        {
            string safe = content ?? string.Empty;
            var res = new PromptInjectionScanResult
            {
                WrappedUntrustedContent = $"<{sourceLabel}>\n{safe}\n</{sourceLabel}>"
            };
            foreach (var r in Rules)
            {
                if (r.Pattern.IsMatch(safe))
                {
                    res.Suspicious = true;
                    res.MatchedPatterns.Add(r.Name);
                }
            }
            return res;
        }
    }
}
