using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

namespace XRAI.Toolkit.Runtime
{
    /// <summary>
    /// Structured diagnostic event recorded by toolkit runtime components.
    /// </summary>
    public readonly struct DiagnosticEvent
    {
        public string Source { get; }
        public string Message { get; }
        public DateTime TimestampUtc { get; }

        public DiagnosticEvent(string source, string message, DateTime timestampUtc)
        {
            Source = source;
            Message = message;
            TimestampUtc = timestampUtc;
        }
    }

    /// <summary>
    /// Thread-safe, domain-reload-clean registry for diagnostic events and deterministic test signals.
    /// </summary>
    public static class ToolkitDiagnosticRegistry
    {
        private static readonly object SyncLock = new object();
        private static readonly List<DiagnosticEvent> Events = new List<DiagnosticEvent>();
        private static readonly Dictionary<string, string> Signals = new Dictionary<string, string>(StringComparer.Ordinal);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnDomainReload()
        {
            Reset();
        }

        private static readonly Regex SensitiveRegex = new Regex(
            @"(Bearer\s+[A-Za-z0-9\-\._~\+\/]+=*|(?:token|password|secret|api_key)\s*[=:]\s*\S+)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static string RedactSensitive(string input)
        {
            if (string.IsNullOrEmpty(input)) return string.Empty;
            return SensitiveRegex.Replace(input, "[REDACTED]");
        }

        public static void RecordEvent(string source, string message)
        {
            lock (SyncLock)
            {
                Events.Add(new DiagnosticEvent(source ?? string.Empty, RedactSensitive(message), DateTime.UtcNow));
            }
        }

        public static IReadOnlyList<DiagnosticEvent> GetEventsSnapshot()
        {
            lock (SyncLock)
            {
                return Events.ToArray();
            }
        }

        public static void SetSignal(string key, string value)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                return;
            }

            lock (SyncLock)
            {
                Signals[key] = value ?? string.Empty;
            }
        }

        public static bool TryGetSignal(string key, out string value)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                value = null;
                return false;
            }

            lock (SyncLock)
            {
                return Signals.TryGetValue(key, out value);
            }
        }

        public static void ClearSignal(string key)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                return;
            }

            lock (SyncLock)
            {
                Signals.Remove(key);
            }
        }

        public static void Reset()
        {
            lock (SyncLock)
            {
                Events.Clear();
                Signals.Clear();
            }
        }
    }
}
