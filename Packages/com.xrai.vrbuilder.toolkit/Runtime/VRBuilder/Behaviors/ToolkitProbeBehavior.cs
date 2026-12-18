using System.Collections;
using System.Runtime.Serialization;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.Scripting;
using VRBuilder.Core;
using VRBuilder.Core.Attributes;
using VRBuilder.Core.Behaviors;
using XRAI.Toolkit.Runtime;

namespace XRAI.Toolkit.VRBuilder.Behaviors
{
    /// <summary>
    /// Minimal diagnostic behavior that records a structured event on activation without blocking the main thread.
    /// </summary>
    [DataContract(IsReference = true)]
    public class ToolkitProbeBehavior : Behavior<ToolkitProbeBehavior.EntityData>
    {
        [DisplayName("Diagnostic Probe")]
        [DataContract(IsReference = true)]
        public class EntityData : IBehaviorData
        {
            [DataMember]
            [DisplayName("Message")]
            [DisplayTooltip("Diagnostic message recorded when this step activates.")]
            public string Message { get; set; } = "Toolkit diagnostic probe activated.";

            [DataMember]
            [DisplayName("Emit Signal")]
            [DisplayTooltip("If enabled, sets the deterministic signal key/value upon completion.")]
            public bool EmitSignalOnComplete { get; set; } = true;

            [DataMember]
            [DisplayName("Signal Key")]
            [DisplayTooltip("Deterministic signal key written to ToolkitDiagnosticRegistry.")]
            public string SignalKey { get; set; } = "probe.ready";

            [DataMember]
            [DisplayName("Signal Value")]
            [DisplayTooltip("Deterministic signal value written to ToolkitDiagnosticRegistry.")]
            public string SignalValue { get; set; } = "ok";

            public Metadata Metadata { get; set; }

            [IgnoreDataMember]
            public string Name => string.IsNullOrWhiteSpace(Message)
                ? "Diagnostic Probe"
                : $"Diagnostic Probe: {Message}";
        }

        [JsonConstructor, Preserve]
        public ToolkitProbeBehavior() : this("Toolkit diagnostic probe activated.", true, "probe.ready", "ok")
        {
        }

        public ToolkitProbeBehavior(string message, bool emitSignalOnComplete = true, string signalKey = "probe.ready", string signalValue = "ok")
        {
            Data.Message = message;
            Data.EmitSignalOnComplete = emitSignalOnComplete;
            Data.SignalKey = signalKey;
            Data.SignalValue = signalValue;
        }

        private class ActivatingProcess : StageProcess<EntityData>
        {
            private bool _completedNormally;

            public ActivatingProcess(EntityData data) : base(data)
            {
            }

            public override void Start()
            {
                _completedNormally = false;
                ToolkitDiagnosticRegistry.RecordEvent(nameof(ToolkitProbeBehavior), Data.Message);
            }

            public override IEnumerator Update()
            {
                yield return null;
                if (Data.EmitSignalOnComplete && !string.IsNullOrWhiteSpace(Data.SignalKey))
                {
                    ToolkitDiagnosticRegistry.SetSignal(Data.SignalKey, Data.SignalValue);
                }
                _completedNormally = true;
            }

            public override void End()
            {
                if (!_completedNormally)
                {
                    ToolkitDiagnosticRegistry.RecordEvent(nameof(ToolkitProbeBehavior), "Ended without normal completion.");
                }
            }

            public override void FastForward()
            {
            }
        }

        public override IStageProcess GetActivatingProcess()
        {
            return new ActivatingProcess(Data);
        }
    }
}
