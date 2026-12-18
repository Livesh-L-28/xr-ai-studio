using System.Collections;
using System.Runtime.Serialization;
using Newtonsoft.Json;
using UnityEngine.Scripting;
using VRBuilder.Core;
using VRBuilder.Core.Attributes;
using VRBuilder.Core.Behaviors;
using XRAI.Toolkit.Runtime.Context;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Session;

namespace XRAI.Toolkit.VRBuilder.Behaviors
{
    [DataContract(IsReference = true)]
    public class CaptureXrContextBehavior : Behavior<CaptureXrContextBehavior.EntityData>
    {
        [DisplayName("Capture XR Context")]
        [DataContract(IsReference = true)]
        public class EntityData : IBehaviorData
        {
            [DataMember] [DisplayName("Session ID")] public string SessionId { get; set; } = "default";
            [DataMember] [DisplayName("Process ID")] public string ProcessId { get; set; } = "default_process";
            [DataMember] [DisplayName("Step ID")] public string StepId { get; set; } = "current_step";
            public Metadata Metadata { get; set; }
            [IgnoreDataMember] public string Name => $"Capture XR Context ({SessionId})";
        }

        [JsonConstructor, Preserve]
        public CaptureXrContextBehavior() : this("default") { }

        public CaptureXrContextBehavior(string sessionId, string processId = "default_process", string stepId = "current_step")
        {
            Data.SessionId = string.IsNullOrWhiteSpace(sessionId) ? "default" : sessionId;
            Data.ProcessId = processId;
            Data.StepId = stepId;
        }

        private class ActivatingProcess : StageProcess<EntityData>
        {
            public ActivatingProcess(EntityData data) : base(data) { }

            public override void Start()
            {
                AiSessionManager.BeginSession(Data.ProcessId, Data.SessionId);
                IXrContextProvider provider = AiToolkitRuntimeRegistry.ContextProvider ?? new ContextManager();
                XrContextSnapshot snapshot = provider.CaptureContext(Data.SessionId, Data.ProcessId, Data.StepId);
                AiSessionManager.BeginRequest(Data.SessionId, Data.StepId, System.Guid.NewGuid().ToString("N"), snapshot);
            }

            public override IEnumerator Update() { yield break; }
            public override void End() { }
            public override void FastForward() { }
        }

        public override IStageProcess GetActivatingProcess() => new ActivatingProcess(Data);
    }
}
