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
    public class ApprovedActionCondition : Condition<ApprovedActionCondition.EntityData>
    {
        [DisplayName("Approved Action")]
        [DataContract(IsReference = true)]
        public class EntityData : IConditionData
        {
            [DataMember] [DisplayName("Session ID")] public string SessionId { get; set; } = "default";
            public bool IsCompleted { get; set; }
            [IgnoreDataMember] [HideInProcessInspector] public string Name => $"Approved Action ({SessionId})";
            public Metadata Metadata { get; set; }
        }

        private class ActiveProcess : BaseActiveProcessOverCompletable<EntityData>
        {
            public ActiveProcess(EntityData data) : base(data) { }
            protected override bool CheckIfCompleted() =>
                AiSessionManager.TryGetSession(Data.SessionId, out AiSessionContext s)
                && s.LastActionValidation != null
                && s.LastActionValidation.IsPermitted;
        }

        [JsonConstructor, Preserve] public ApprovedActionCondition() : this("default") { }
        public ApprovedActionCondition(string sessionId) => Data.SessionId = string.IsNullOrWhiteSpace(sessionId) ? "default" : sessionId;
        public override IStageProcess GetActiveProcess() => new ActiveProcess(Data);
    }

    [DataContract(IsReference = true)]
    public class SopPreconditionsSatisfiedCondition : Condition<SopPreconditionsSatisfiedCondition.EntityData>
    {
        [DisplayName("SOP Preconditions Satisfied")]
        [DataContract(IsReference = true)]
        public class EntityData : IConditionData
        {
            [DataMember] [DisplayName("Session ID")] public string SessionId { get; set; } = "default";
            public bool IsCompleted { get; set; }
            [IgnoreDataMember] [HideInProcessInspector] public string Name => $"SOP Preconditions Satisfied ({SessionId})";
            public Metadata Metadata { get; set; }
        }

        private class ActiveProcess : BaseActiveProcessOverCompletable<EntityData>
        {
            public ActiveProcess(EntityData data) : base(data) { }
            protected override bool CheckIfCompleted() =>
                AiSessionManager.TryGetSession(Data.SessionId, out AiSessionContext s)
                && s.LastSopResult != null
                && s.LastSopResult.Satisfied;
        }

        [JsonConstructor, Preserve] public SopPreconditionsSatisfiedCondition() : this("default") { }
        public SopPreconditionsSatisfiedCondition(string sessionId) => Data.SessionId = string.IsNullOrWhiteSpace(sessionId) ? "default" : sessionId;
        public override IStageProcess GetActiveProcess() => new ActiveProcess(Data);
    }

    [DataContract(IsReference = true)]
    public class EvaluationPassedCondition : Condition<EvaluationPassedCondition.EntityData>
    {
        [DisplayName("Evaluation Passed")]
        [DataContract(IsReference = true)]
        public class EntityData : IConditionData
        {
            [DataMember] [DisplayName("Session ID")] public string SessionId { get; set; } = "default";
            public bool IsCompleted { get; set; }
            [IgnoreDataMember] [HideInProcessInspector] public string Name => $"Evaluation Passed ({SessionId})";
            public Metadata Metadata { get; set; }
        }

        private class ActiveProcess : BaseActiveProcessOverCompletable<EntityData>
        {
            public ActiveProcess(EntityData data) : base(data) { }
            protected override bool CheckIfCompleted() =>
                AiSessionManager.TryGetSession(Data.SessionId, out AiSessionContext s)
                && s.LastEvaluationResult != null
                && s.LastEvaluationResult.Passed;
        }

        [JsonConstructor, Preserve] public EvaluationPassedCondition() : this("default") { }
        public EvaluationPassedCondition(string sessionId) => Data.SessionId = string.IsNullOrWhiteSpace(sessionId) ? "default" : sessionId;
        public override IStageProcess GetActiveProcess() => new ActiveProcess(Data);
    }
}
