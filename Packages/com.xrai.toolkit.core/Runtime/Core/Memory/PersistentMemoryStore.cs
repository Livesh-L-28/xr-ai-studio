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
        private static readonly object StorageLock = new object();
        private static string DefaultFilePath => Path.Combine(Application.persistentDataPath, "xrai_persistent_memory.json");

        public static void SaveSession(
            string sessionId,
            IReadOnlyList<ConversationTurn> turns,
            string summary = "",
            bool enablePersistence = false,
            int maxRetainedTurns = 20,
            string overridePath = null)
        {
            lock (StorageLock)
            {
            if (!enablePersistence || string.IsNullOrWhiteSpace(sessionId)) return;

            string path = string.IsNullOrWhiteSpace(overridePath) ? DefaultFilePath : overridePath;
            Dictionary<string, PersistentSessionRecord> all = LoadAllRaw(path, strict: true);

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
            WriteAtomic(path, all);
            }
        }

        public static PersistentSessionRecord LoadSession(string sessionId, string overridePath = null)
        {
            lock (StorageLock)
            {
            if (string.IsNullOrWhiteSpace(sessionId)) return null;
            string path = string.IsNullOrWhiteSpace(overridePath) ? DefaultFilePath : overridePath;
            Dictionary<string, PersistentSessionRecord> all = LoadAllRaw(path);
            return all.TryGetValue(sessionId, out PersistentSessionRecord rec) ? rec : null;
            }
        }

        public static bool DeleteSession(string sessionId, string overridePath = null)
        {
            lock (StorageLock)
            {
            if (string.IsNullOrWhiteSpace(sessionId)) return false;
            string path = string.IsNullOrWhiteSpace(overridePath) ? DefaultFilePath : overridePath;
            Dictionary<string, PersistentSessionRecord> all = LoadAllRaw(path, strict: true);
            if (!all.Remove(sessionId)) return false;
            WriteAtomic(path, all);
            return true;
            }
        }

        public static bool TryEditTurn(string sessionId, int index, DateTime expectedTimestampUtc, string content, string overridePath = null)
        {
            if (string.IsNullOrWhiteSpace(sessionId) || string.IsNullOrWhiteSpace(content) || content.Length > 65536)
                throw new ArgumentException("Supply a session and bounded nonempty replacement text.");
            lock (StorageLock)
            {
                string path = string.IsNullOrWhiteSpace(overridePath) ? DefaultFilePath : overridePath;
                var all = LoadAllRaw(path, strict: true);
                if (!all.TryGetValue(sessionId, out var record) || record?.Turns == null || index < 0 || index >= record.Turns.Count ||
                    record.Turns[index] == null || record.Turns[index].TimestampUtc != expectedTimestampUtc) return false;
                record.Turns[index].Content = ToolkitDiagnosticRegistry.RedactSensitive(content);
                record.UpdatedAtUtc = DateTime.UtcNow;
                WriteAtomic(path, all);
                return true;
            }
        }

        private static void WriteAtomic(string path, Dictionary<string, PersistentSessionRecord> records)
        {
            string absolute = Path.GetFullPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(absolute));
            string temporary = absolute + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temporary, JsonConvert.SerializeObject(records, Formatting.Indented));
                if (File.Exists(absolute)) File.Replace(temporary, absolute, null);
                else File.Move(temporary, absolute);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }

        private static Dictionary<string, PersistentSessionRecord> LoadAllRaw(string path, bool strict = false)
        {
            if (!File.Exists(path)) return new Dictionary<string, PersistentSessionRecord>(StringComparer.Ordinal);
            try
            {
                var records = JsonConvert.DeserializeObject<Dictionary<string, PersistentSessionRecord>>(File.ReadAllText(path));
                if (records == null && strict) throw new InvalidDataException("Persistent memory is invalid; original file was preserved.");
                return records ?? new Dictionary<string, PersistentSessionRecord>(StringComparer.Ordinal);
            }
            catch when (!strict)
            {
                return new Dictionary<string, PersistentSessionRecord>(StringComparer.Ordinal);
            }
        }
    }
}
