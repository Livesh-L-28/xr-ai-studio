using System.Collections;
using System.Runtime.Serialization;
using Newtonsoft.Json;
using UnityEngine.Scripting;
using VRBuilder.Core;
using VRBuilder.Core.Attributes;
using VRBuilder.Core.Behaviors;
using XRAI.Toolkit.Runtime.Context;

namespace XRAI.Toolkit.VRBuilder.Behaviors
{
    [DataContract(IsReference = true)]
    public class UpdateSessionContextBehavior : Behavior<UpdateSessionContextBehavior.EntityData>
    {
        [DisplayName("Update Session Context")]
        [DataContract(IsReference = true)]
        public class EntityData : IBehaviorData
        {
            [DataMember] [DisplayName("Session ID")] public string SessionId { get; set; } = "default";
            [DataMember] [DisplayName("Object ID")] public string ObjectId { get; set; } = string.Empty;
            [DataMember] [DisplayName("Action Name")] public string ActionName { get; set; } = string.Empty;
            public Metadata Metadata { get; set; }
            [IgnoreDataMember] public string Name => $"Update Context ({ObjectId}: {ActionName})";
        }

        [JsonConstructor, Preserve]
        public UpdateSessionContextBehavior() : this("default", "", "") { }

        public UpdateSessionContextBehavior(string sessionId, string objectId, string actionName)
        {
            Data.SessionId = string.IsNullOrWhiteSpace(sessionId) ? "default" : sessionId;
            Data.ObjectId = objectId ?? string.Empty;
            Data.ActionName = actionName ?? string.Empty;
        }

        private class ActivatingProcess : StageProcess<EntityData>
        {
            public ActivatingProcess(EntityData data) : base(data) { }
            public override void Start() => ContextManager.RecordInteraction(Data.SessionId, Data.ObjectId, Data.ActionName);
            public override IEnumerator Update() { yield break; }
            public override void End() { }
            public override void FastForward() { }
        }

        public override IStageProcess GetActivatingProcess() => new ActivatingProcess(Data);
    }
}
