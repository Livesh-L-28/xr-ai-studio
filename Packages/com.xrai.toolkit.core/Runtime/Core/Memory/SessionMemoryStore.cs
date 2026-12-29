using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace XRAI.Toolkit.Runtime.Memory
{
    public readonly struct ConversationTurn
    {
        public string Role { get; }
        public string Content { get; }
        public DateTime TimestampUtc { get; }

        public ConversationTurn(string role, string content, DateTime timestampUtc)
        {
            Role = role;
            Content = content;
            TimestampUtc = timestampUtc;
        }
    }

    /// <summary>
    /// Bounded, session-isolated, in-memory conversation history (no persistent private storage).
    /// </summary>
    public static class SessionMemoryStore
    {
        private static readonly object SyncLock = new object();
        private static readonly Dictionary<string, List<ConversationTurn>> History = new Dictionary<string, List<ConversationTurn>>(StringComparer.Ordinal);
        private static bool _sceneHookRegistered;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void OnDomainReload()
        {
            ResetAll();
            if (!_sceneHookRegistered)
            {
                SceneManager.sceneUnloaded += _ => ResetAll();
                _sceneHookRegistered = true;
            }
        }

        public static void AppendTurn(string sessionId, string role, string content, int maxHistoryTurns = 10)
        {
            if (string.IsNullOrWhiteSpace(sessionId) || string.IsNullOrWhiteSpace(content)) return;
            int limit = Math.Max(1, maxHistoryTurns);

            lock (SyncLock)
            {
                if (!History.TryGetValue(sessionId, out List<ConversationTurn> turns))
                {
                    turns = new List<ConversationTurn>();
                    History[sessionId] = turns;
                }
                turns.Add(new ConversationTurn(role ?? "user", content, DateTime.UtcNow));
                while (turns.Count > limit)
                {
                    turns.RemoveAt(0);
                }
            }
        }

        public static IReadOnlyList<ConversationTurn> GetTurns(string sessionId)
        {
            if (string.IsNullOrWhiteSpace(sessionId)) return Array.Empty<ConversationTurn>();
            lock (SyncLock)
            {
                return History.TryGetValue(sessionId, out List<ConversationTurn> turns)
                    ? turns.ToArray()
                    : Array.Empty<ConversationTurn>();
            }
        }

        public static bool TryEditTurn(string sessionId, int index, DateTime expectedTimestampUtc, string content)
        {
            if (string.IsNullOrWhiteSpace(sessionId) || string.IsNullOrWhiteSpace(content) || content.Length > 65536)
                throw new ArgumentException("Supply a session and bounded nonempty replacement text.");
            lock (SyncLock)
            {
                if (!History.TryGetValue(sessionId, out var turns) || index < 0 || index >= turns.Count ||
                    turns[index].TimestampUtc != expectedTimestampUtc) return false;
                var turn = turns[index];
                turns[index] = new ConversationTurn(turn.Role, content, turn.TimestampUtc);
                return true;
            }
        }

        public static void ClearSession(string sessionId)
        {
            if (string.IsNullOrWhiteSpace(sessionId)) return;
            lock (SyncLock)
            {
                History.Remove(sessionId);
            }
        }

        public static void ResetAll()
        {
            lock (SyncLock)
            {
                History.Clear();
            }
        }
    }
}
