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
    /// Completes only when the target AI session has a valid Succeeded response.
    /// Never completes on Pending, Cancelled, Failed, TimedOut, or ValidationFailed.
    /// </summary>
    [DataContract(IsReference = true)]
    public class AiResponseSucceededCondition : Condition<AiResponseSucceededCondition.EntityData>
    {
        [DisplayName("AI Response Succeeded")]
        [DataContract(IsReference = true)]
        public class EntityData : IConditionData
        {
            [DataMember]
            [DisplayName("Session ID")]
            [DisplayTooltip("Session identifier to observe in AiSessionManager.")]
            public string SessionId { get; set; } = "default";

            public bool IsCompleted { get; set; }

            [IgnoreDataMember]
            [HideInProcessInspector]
            public string Name => $"AI Response Succeeded ({SessionId})";

            public Metadata Metadata { get; set; }
        }

        private class ActiveProcess : BaseActiveProcessOverCompletable<EntityData>
        {
            public ActiveProcess(EntityData data) : base(data)
            {
            }

            protected override bool CheckIfCompleted()
            {
                if (!AiSessionManager.TryGetSession(Data.SessionId, out AiSessionContext session))
                {
                    return false;
                }

                return session.LastStatus == AiRequestStatus.Succeeded
                    && session.LastValidation != null
                    && session.LastValidation.IsValid;
            }
        }

        [JsonConstructor, Preserve]
        public AiResponseSucceededCondition() : this("default")
        {
        }

        public AiResponseSucceededCondition(string sessionId)
        {
            Data.SessionId = string.IsNullOrWhiteSpace(sessionId) ? "default" : sessionId;
        }

        public override IStageProcess GetActiveProcess()
        {
            return new ActiveProcess(Data);
        }
    }
}
