using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace XRAI.Toolkit.Runtime.Memory
{
    [Serializable]
    public sealed class PersistentSessionRecord
    {
        public string SessionId = string.Empty;
        public string Summary = string.Empty;
        public DateTime UpdatedAtUtc = DateTime.UtcNow;
        public List<StoredTurn> Turns = new List<StoredTurn>();
    }

    [Serializable]
    public sealed class StoredTurn
    {
        public string Role = string.Empty;
        public string Content = string.Empty;
        public DateTime TimestampUtc = DateTime.UtcNow;
    }

    /// <summary>
    /// Opt-in persistent conversation memory with retention limits, redaction, session isolation, and deletion.
    /// Never writes to disk unless enablePersistence is explicitly true.
    /// </summary>
    public static class PersistentMemoryStore
    {
        private static string DefaultFilePath => Path.Combine(Application.persistentDataPath, "xrai_persistent_memory.json");

        public static void SaveSession(
            string sessionId,
            IReadOnlyList<ConversationTurn> turns,
            string summary = "",
            bool enablePersistence = false,
            int maxRetainedTurns = 20,
            string overridePath = null)
        {
            if (!enablePersistence || string.IsNullOrWhiteSpace(sessionId)) return;

            string path = string.IsNullOrWhiteSpace(overridePath) ? DefaultFilePath : overridePath;
            Dictionary<string, PersistentSessionRecord> all = LoadAllRaw(path);

            int cap = Math.Max(1, maxRetainedTurns);
            var trimmed = (turns ?? Array.Empty<ConversationTurn>())
                .Skip(Math.Max(0, (turns?.Count ?? 0) - cap))
                .Select(t => new StoredTurn
                {
                    Role = t.Role,
                    Content = ToolkitDiagnosticRegistry.RedactSensitive(t.Content),
                    TimestampUtc = t.TimestampUtc
                })
                .ToList();

            all[sessionId] = new PersistentSessionRecord
            {
                SessionId = sessionId,
                Summary = ToolkitDiagnosticRegistry.RedactSensitive(summary),
                UpdatedAtUtc = DateTime.UtcNow,
                Turns = trimmed
            };

            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(path, JsonConvert.SerializeObject(all, Formatting.Indented));
        }

        public static PersistentSessionRecord LoadSession(string sessionId, string overridePath = null)
        {
            if (string.IsNullOrWhiteSpace(sessionId)) return null;
            string path = string.IsNullOrWhiteSpace(overridePath) ? DefaultFilePath : overridePath;
            Dictionary<string, PersistentSessionRecord> all = LoadAllRaw(path);
            return all.TryGetValue(sessionId, out PersistentSessionRecord rec) ? rec : null;
        }

        public static bool DeleteSession(string sessionId, string overridePath = null)
        {
            if (string.IsNullOrWhiteSpace(sessionId)) return false;
            string path = string.IsNullOrWhiteSpace(overridePath) ? DefaultFilePath : overridePath;
            Dictionary<string, PersistentSessionRecord> all = LoadAllRaw(path);
            if (!all.Remove(sessionId)) return false;
            File.WriteAllText(path, JsonConvert.SerializeObject(all, Formatting.Indented));
            return true;
        }

        private static Dictionary<string, PersistentSessionRecord> LoadAllRaw(string path)
        {
            if (!File.Exists(path)) return new Dictionary<string, PersistentSessionRecord>(StringComparer.Ordinal);
            try
            {
                return JsonConvert.DeserializeObject<Dictionary<string, PersistentSessionRecord>>(File.ReadAllText(path))
                    ?? new Dictionary<string, PersistentSessionRecord>(StringComparer.Ordinal);
            }
            catch
            {
                return new Dictionary<string, PersistentSessionRecord>(StringComparer.Ordinal);
            }
        }
    }
}
