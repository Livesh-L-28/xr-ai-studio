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

        private string EffectiveSessionId
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(sessionId) && sessionId != "sess-quick-1") return sessionId;
                var assistant = GetComponent<AiAssistantComponent>();
                if (assistant != null) return assistant.SessionId;
                sessionId = "sess-" + System.Guid.NewGuid().ToString("N");
                return sessionId;
            }
        }

        public void RecordUserTurn(string text) => SessionMemoryStore.AppendTurn(EffectiveSessionId, "user", text, maxTurns);
        public void RecordAssistantTurn(string text) => SessionMemoryStore.AppendTurn(EffectiveSessionId, "assistant", text, maxTurns);
        public IReadOnlyList<ConversationTurn> GetTurns() => SessionMemoryStore.GetTurns(EffectiveSessionId);

        public void SaveIfOptedIn(string summary = "")
            => PersistentMemoryStore.SaveSession(EffectiveSessionId, SessionMemoryStore.GetTurns(EffectiveSessionId), summary, enablePersistentStorage, maxTurns);

        public void ClearMemory()
        {
            SessionMemoryStore.ClearSession(EffectiveSessionId);
            PersistentMemoryStore.DeleteSession(EffectiveSessionId);
        }
    }
}
