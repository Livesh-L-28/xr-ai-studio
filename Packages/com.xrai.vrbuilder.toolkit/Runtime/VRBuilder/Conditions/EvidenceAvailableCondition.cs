using System.Runtime.Serialization;
using Newtonsoft.Json;
using UnityEngine.Scripting;
using VRBuilder.Core;
using VRBuilder.Core.Attributes;
using VRBuilder.Core.Conditions;
using XRAI.Toolkit.Runtime.Session;

namespace XRAI.Toolkit.VRBuilder.Conditions
{
    [DataContract(IsReference = true)]
    public class EvidenceAvailableCondition : Condition<EvidenceAvailableCondition.EntityData>
    {
        [DisplayName("Evidence Available")]
        [DataContract(IsReference = true)]
        public class EntityData : IConditionData
        {
            [DataMember]
            [DisplayName("Session ID")]
            public string SessionId { get; set; } = "default";

            public bool IsCompleted { get; set; }

            [IgnoreDataMember]
            [HideInProcessInspector]
            public string Name => $"Evidence Available ({SessionId})";

            public Metadata Metadata { get; set; }
        }

        private class ActiveProcess : BaseActiveProcessOverCompletable<EntityData>
        {
            public ActiveProcess(EntityData data) : base(data) { }

            protected override bool CheckIfCompleted()
            {
                if (!AiSessionManager.TryGetSession(Data.SessionId, out AiSessionContext session))
                {
                    return false;
                }

                bool hasRetrieved = session.LastKnowledgeResult != null
                    && session.LastKnowledgeResult.Evidence != null
                    && session.LastKnowledgeResult.Evidence.Count > 0;

                bool hasCitations = session.LastResponse?.Citations != null
                    && session.LastResponse.Citations.Count > 0;

                return hasRetrieved || hasCitations;
            }
        }

        [JsonConstructor, Preserve]
        public EvidenceAvailableCondition() : this("default") { }

        public EvidenceAvailableCondition(string sessionId)
        {
            Data.SessionId = string.IsNullOrWhiteSpace(sessionId) ? "default" : sessionId;
        }

        public override IStageProcess GetActiveProcess() => new ActiveProcess(Data);
    }
}
