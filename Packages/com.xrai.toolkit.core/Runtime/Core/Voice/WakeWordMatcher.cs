using System;

namespace XRAI.Toolkit.Runtime.Voice
{
    /// <summary>
    /// Configurable wake-word matcher operating on finalized or streaming STT transcripts (E05).
    /// </summary>
    public sealed class WakeWordMatcher
    {
        public string WakePhrase { get; set; } = "hey assistant";

        public bool Matches(string transcript, out string remainder)
        {
            remainder = string.Empty;
            if (string.IsNullOrWhiteSpace(transcript) || string.IsNullOrWhiteSpace(WakePhrase))
                return false;

            int idx = transcript.IndexOf(WakePhrase, StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return false;

            remainder = transcript.Substring(idx + WakePhrase.Length).Trim(' ', ',', '.', ':', '!');
            return true;
        }
    }
}
