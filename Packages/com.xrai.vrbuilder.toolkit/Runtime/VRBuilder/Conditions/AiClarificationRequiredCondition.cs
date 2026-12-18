using System.Runtime.Serialization;
using Newtonsoft.Json;
using UnityEngine.Scripting;
using VRBuilder.Core;
using VRBuilder.Core.Attributes;
using VRBuilder.Core.Conditions;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Session;

namespace XRAI.Toolkit.VRBuilder.Conditions
{
    /// <summary>
    /// Completes ONLY when the target AI session has a valid ClarificationRequired response.
    /// Clarification is neither a transport failure nor procedural completion.
    /// </summary>
    [DataContract(IsReference = true)]
    public class AiClarificationRequiredCondition : Condition<AiClarificationRequiredCondition.EntityData>
    {
        [DisplayName("AI Clarification Required")]
        [DataContract(IsReference = true)]
        public class EntityData : IConditionData
        {
            [DataMember]
            [DisplayName("Session ID")]
            public string SessionId { get; set; } = "default";

            public bool IsCompleted { get; set; }

            [IgnoreDataMember]
            [HideInProcessInspector]
            public string Name => $"AI Clarification Required ({SessionId})";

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

                return session.LastStatus == AiRequestStatus.ClarificationRequired
                    && session.LastValidation != null
                    && session.LastValidation.IsValid;
            }
        }

        [JsonConstructor, Preserve]
        public AiClarificationRequiredCondition() : this("default") { }

        public AiClarificationRequiredCondition(string sessionId)
        {
            Data.SessionId = string.IsNullOrWhiteSpace(sessionId) ? "default" : sessionId;
        }

        public override IStageProcess GetActiveProcess() => new ActiveProcess(Data);
    }
}
