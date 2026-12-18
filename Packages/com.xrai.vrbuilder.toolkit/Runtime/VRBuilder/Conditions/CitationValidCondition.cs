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
    public class CitationValidCondition : Condition<CitationValidCondition.EntityData>
    {
        [DisplayName("Citation Valid")]
        [DataContract(IsReference = true)]
        public class EntityData : IConditionData
        {
            [DataMember]
            [DisplayName("Session ID")]
            public string SessionId { get; set; } = "default";

            public bool IsCompleted { get; set; }

            [IgnoreDataMember]
            [HideInProcessInspector]
            public string Name => $"Citation Valid ({SessionId})";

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

                return session.LastCitationValidation != null
                    && session.LastCitationValidation.CitationStructureValid
                    && !session.LastCitationValidation.HasUnresolvedCitations;
            }
        }

        [JsonConstructor, Preserve]
        public CitationValidCondition() : this("default") { }

        public CitationValidCondition(string sessionId)
        {
            Data.SessionId = string.IsNullOrWhiteSpace(sessionId) ? "default" : sessionId;
        }

        public override IStageProcess GetActiveProcess() => new ActiveProcess(Data);
    }
}
