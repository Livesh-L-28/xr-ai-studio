using System;
using System.Text;

namespace XRAI.Toolkit.Runtime.Providers
{
    /// <summary>
    /// Streaming-safe filter that strips &lt;think&gt;...&lt;/think&gt; reasoning blocks
    /// (including unmatched &lt;/think&gt; tags) even when split across streaming token chunks.
    /// </summary>
    public sealed class ThinkingTagStreamFilter
    {
        private const string OpenTag = "<think>";
        private const string CloseTag = "</think>";

        private readonly StringBuilder _buffer = new StringBuilder();
        private bool _insideThink;

        public string Push(string chunk)
        {
            if (string.IsNullOrEmpty(chunk)) return string.Empty;
            _buffer.Append(chunk);

            var output = new StringBuilder();
            while (_buffer.Length > 0)
            {
                string current = _buffer.ToString();
                if (_insideThink)
                {
                    int closeIdx = current.IndexOf(CloseTag, StringComparison.OrdinalIgnoreCase);
                    if (closeIdx >= 0)
                    {
                        _buffer.Remove(0, closeIdx + CloseTag.Length);
                        _insideThink = false;
                        continue;
                    }

                    int keep = PartialSuffixLength(current, CloseTag);
                    if (current.Length > keep)
                    {
                        _buffer.Remove(0, current.Length - keep);
                    }
                    break;
                }
                else
                {
                    int openIdx = current.IndexOf(OpenTag, StringComparison.OrdinalIgnoreCase);
                    int closeIdx = current.IndexOf(CloseTag, StringComparison.OrdinalIgnoreCase);

                    // Handle orphan </think> if model emitted reasoning without opening <think>
                    if (closeIdx >= 0 && (openIdx < 0 || closeIdx < openIdx))
                    {
                        output.Clear();
                        _buffer.Remove(0, closeIdx + CloseTag.Length);
                        continue;
                    }

                    if (openIdx >= 0)
                    {
                        if (openIdx > 0) output.Append(current, 0, openIdx);
                        _buffer.Remove(0, openIdx + OpenTag.Length);
                        _insideThink = true;
                        continue;
                    }

                    int keep = Math.Max(PartialSuffixLength(current, OpenTag), PartialSuffixLength(current, CloseTag));
                    int emitLen = current.Length - keep;
                    if (emitLen > 0)
                    {
                        output.Append(current, 0, emitLen);
                        _buffer.Remove(0, emitLen);
                    }
                    break;
                }
            }

            return output.ToString();
        }

        public string Flush()
        {
            if (_insideThink || _buffer.Length == 0)
            {
                _buffer.Clear();
                return string.Empty;
            }
            string rem = _buffer.ToString();
            _buffer.Clear();
            return rem;
        }

        public static string Strip(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            var filter = new ThinkingTagStreamFilter();
            string head = filter.Push(text);
            string tail = filter.Flush();
            string result = (head + tail).Trim();
            // Safety pass in case an orphan </think> appeared after an earlier emitted chunk
            int lastClose = result.LastIndexOf(CloseTag, StringComparison.OrdinalIgnoreCase);
            if (lastClose >= 0)
            {
                result = result.Substring(lastClose + CloseTag.Length).Trim();
            }
            return result;
        }

        private static int PartialSuffixLength(string text, string tag)
        {
            int maxCheck = Math.Min(text.Length, tag.Length - 1);
            for (int len = maxCheck; len >= 1; len--)
            {
                if (text.EndsWith(tag.Substring(0, len), StringComparison.OrdinalIgnoreCase))
                {
                    return len;
                }
            }
            return 0;
        }
    }
}
