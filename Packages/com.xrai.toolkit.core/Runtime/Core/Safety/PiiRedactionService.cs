using System.Text.RegularExpressions;

namespace XRAI.Toolkit.Runtime.Safety
{
    /// <summary>
    /// Deterministic PII and secret redaction utility for logs, prompts, and audit traces.
    /// Redacts email addresses, bearer/API keys, and phone-number patterns.
    /// </summary>
    public static class PiiRedactionService
    {
        private static readonly Regex EmailRegex = new Regex(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}", RegexOptions.Compiled);
        private static readonly Regex BearerRegex = new Regex(@"(?i)(bearer\s+)[A-Za-z0-9\-._~+/]+=*", RegexOptions.Compiled);
        private static readonly Regex ApiKeyRegex = new Regex(@"\b(sk-[A-Za-z0-9]{12,}|AIza[0-9A-Za-z\-_]{20,})\b", RegexOptions.Compiled);
        private static readonly Regex PhoneRegex = new Regex(@"\b\+?\d[\d\-\s]{8,}\d\b", RegexOptions.Compiled);

        public static string Redact(string input)
        {
            if (string.IsNullOrEmpty(input)) return input ?? string.Empty;
            string s = EmailRegex.Replace(input, "[REDACTED_EMAIL]");
            s = BearerRegex.Replace(s, "$1[REDACTED_TOKEN]");
            s = ApiKeyRegex.Replace(s, "[REDACTED_API_KEY]");
            s = PhoneRegex.Replace(s, "[REDACTED_PHONE]");
            return s;
        }
    }
}
