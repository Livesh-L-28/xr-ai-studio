using System;
using System.Collections.Generic;
using System.Text;

namespace XRAI.Toolkit.Runtime.Memory
{
    /// <summary>
    /// Deterministic extractive conversation summarizer for keeping session context within token budgets (G07).
    /// </summary>
    public static class ConversationSummarizer
    {
        public static string SummarizeTurns(IReadOnlyList<ConversationTurn> turns, int maxChars = 600)
        {
            if (turns == null || turns.Count == 0 || maxChars <= 0) return string.Empty;
            var sb = new StringBuilder();
            for (int i = 0; i < turns.Count; i++)
            {
                var t = turns[i];
                string line = $"{t.Role}: {t.Content.Trim()}";
                if (sb.Length + line.Length + 1 > maxChars)
                {
                    int rem = maxChars - sb.Length;
                    if (rem > 12) sb.Append(line.Substring(0, rem));
                    break;
                }
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(line);
            }
            return sb.ToString();
        }
    }
}
