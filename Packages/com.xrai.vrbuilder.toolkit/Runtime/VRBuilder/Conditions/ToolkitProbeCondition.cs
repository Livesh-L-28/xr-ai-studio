using System;
using System.Runtime.Serialization;
using Newtonsoft.Json;
using UnityEngine.Scripting;
using VRBuilder.Core;
using VRBuilder.Core.Attributes;
using VRBuilder.Core.Conditions;
using XRAI.Toolkit.Runtime;

namespace XRAI.Toolkit.VRBuilder.Conditions
{
    /// <summary>
    /// Minimal diagnostic condition that completes only when the expected deterministic signal is present.
    /// </summary>
    [DataContract(IsReference = true)]
    public class ToolkitProbeCondition : Condition<ToolkitProbeCondition.EntityData>
    {
        [DisplayName("Diagnostic Condition")]
        [DataContract(IsReference = true)]
        public class EntityData : IConditionData
        {
            [DataMember]
            [DisplayName("Signal Key")]
            [DisplayTooltip("Deterministic signal key to observe in ToolkitDiagnosticRegistry.")]
            public string SignalKey { get; set; } = "probe.ready";

            [DataMember]
            [DisplayName("Expected Value")]
            [DisplayTooltip("Expected signal value required to complete this condition.")]
            public string ExpectedValue { get; set; } = "ok";

            public bool IsCompleted { get; set; }

            [IgnoreDataMember]
            [HideInProcessInspector]
            public string Name => $"Diagnostic Condition ({SignalKey} == {ExpectedValue})";

            public Metadata Metadata { get; set; }
        }

        private class ActiveProcess : BaseActiveProcessOverCompletable<EntityData>
        {
            public ActiveProcess(EntityData data) : base(data)
            {
            }

            public override void Start()
            {
                base.Start();
            }

            protected override bool CheckIfCompleted()
            {
                if (string.IsNullOrWhiteSpace(Data.SignalKey))
                {
                    return false;
                }

                return ToolkitDiagnosticRegistry.TryGetSignal(Data.SignalKey, out string actual)
                    && string.Equals(actual, Data.ExpectedValue, StringComparison.Ordinal);
            }
        }

        [JsonConstructor, Preserve]
        public ToolkitProbeCondition() : this("probe.ready", "ok")
        {
        }

        public ToolkitProbeCondition(string signalKey, string expectedValue)
        {
            Data.SignalKey = signalKey;
            Data.ExpectedValue = expectedValue;
        }

        public override IStageProcess GetActiveProcess()
        {
            return new ActiveProcess(Data);
        }
    }
}
