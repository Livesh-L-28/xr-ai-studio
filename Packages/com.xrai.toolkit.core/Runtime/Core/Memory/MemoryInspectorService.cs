using System.Collections.Generic;
using Newtonsoft.Json;

namespace XRAI.Toolkit.Runtime.Memory
{
    /// <summary>
    /// Inspection, export, and deletion helper over SessionMemoryStore (G09).
    /// </summary>
    public static class MemoryInspectorService
    {
        public static IReadOnlyList<ConversationTurn> Inspect(string sessionId) =>
            SessionMemoryStore.GetTurns(sessionId);

        public static string ExportJson(string sessionId) =>
            JsonConvert.SerializeObject(SessionMemoryStore.GetTurns(sessionId), Formatting.Indented);

        public static void DeleteSession(string sessionId) =>
            SessionMemoryStore.ClearSession(sessionId);
    }
}
