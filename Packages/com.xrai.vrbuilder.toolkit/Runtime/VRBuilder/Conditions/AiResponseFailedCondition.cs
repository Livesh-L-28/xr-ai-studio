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
    /// Completes when the target AI session ends in Failed, TimedOut, or ValidationFailed.
    /// Does not complete on Pending or Cancelled.
    /// </summary>
    [DataContract(IsReference = true)]
    public class AiResponseFailedCondition : Condition<AiResponseFailedCondition.EntityData>
    {
        [DisplayName("AI Response Failed")]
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
            public string Name => $"AI Response Failed ({SessionId})";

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

                return session.LastStatus == AiRequestStatus.Failed
                    || session.LastStatus == AiRequestStatus.TimedOut
                    || session.LastStatus == AiRequestStatus.ValidationFailed;
            }
        }

        [JsonConstructor, Preserve]
        public AiResponseFailedCondition() : this("default")
        {
        }

        public AiResponseFailedCondition(string sessionId)
        {
            Data.SessionId = string.IsNullOrWhiteSpace(sessionId) ? "default" : sessionId;
        }

        public override IStageProcess GetActiveProcess()
        {
            return new ActiveProcess(Data);
        }
    }
}
