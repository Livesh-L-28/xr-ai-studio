using System.Collections.Generic;
using UnityEngine;
using XRAI.Toolkit.Runtime.Memory;

namespace XRAI.Toolkit.Components
{
    [AddComponentMenu("XR AI Toolkit/AI Memory")]
    public class AiMemoryComponent : MonoBehaviour
    {
        [SerializeField] private string sessionId = "sess-quick-1";
        [SerializeField] private int maxTurns = 10;
        [SerializeField] private bool enablePersistentStorage = false;

        public void RecordUserTurn(string text) => SessionMemoryStore.AppendTurn(sessionId, "user", text, maxTurns);
        public void RecordAssistantTurn(string text) => SessionMemoryStore.AppendTurn(sessionId, "assistant", text, maxTurns);
        public IReadOnlyList<ConversationTurn> GetTurns() => SessionMemoryStore.GetTurns(sessionId);

        public void SaveIfOptedIn(string summary = "")
            => PersistentMemoryStore.SaveSession(sessionId, SessionMemoryStore.GetTurns(sessionId), summary, enablePersistentStorage, maxTurns);

        public void ClearMemory()
        {
            SessionMemoryStore.ClearSession(sessionId);
            PersistentMemoryStore.DeleteSession(sessionId);
        }
    }
}
