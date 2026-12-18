using System;
using System.Runtime.Serialization;
using Newtonsoft.Json;
using UnityEngine.Scripting;
using VRBuilder.Core;
using VRBuilder.Core.Attributes;
using VRBuilder.Core.Conditions;
using XRAI.Toolkit.Runtime.Context;

namespace XRAI.Toolkit.VRBuilder.Conditions
{
    /// <summary>
    /// Completes ONLY when the actual observed state of the target semantic object matches ExpectedValue.
    /// Never completes based on LLM-generated claims.
    /// </summary>
    [DataContract(IsReference = true)]
    public class ObservedStateValidationCondition : Condition<ObservedStateValidationCondition.EntityData>
    {
        [DisplayName("Observed State Validated")]
        [DataContract(IsReference = true)]
        public class EntityData : IConditionData
        {
            [DataMember] [DisplayName("Object ID")] public string ObjectId { get; set; } = string.Empty;
            [DataMember] [DisplayName("State Key")] public string StateKey { get; set; } = string.Empty;
            [DataMember] [DisplayName("Expected Value")] public string ExpectedValue { get; set; } = string.Empty;
            public bool IsCompleted { get; set; }
            [IgnoreDataMember] [HideInProcessInspector] public string Name => $"Observed State ({ObjectId}.{StateKey} == {ExpectedValue})";
            public Metadata Metadata { get; set; }
        }

        private class ActiveProcess : BaseActiveProcessOverCompletable<EntityData>
        {
            public ActiveProcess(EntityData data) : base(data) { }
            protected override bool CheckIfCompleted()
            {
                return ContextManager.TryGetObservedValue(Data.ObjectId, Data.StateKey, out string actual)
                    && string.Equals(actual, Data.ExpectedValue, StringComparison.Ordinal);
            }
        }

        [JsonConstructor, Preserve]
        public ObservedStateValidationCondition() : this("", "", "") { }
        public ObservedStateValidationCondition(string objectId, string stateKey, string expectedValue)
        {
            Data.ObjectId = objectId ?? string.Empty;
            Data.StateKey = stateKey ?? string.Empty;
            Data.ExpectedValue = expectedValue ?? string.Empty;
        }
        public override IStageProcess GetActiveProcess() => new ActiveProcess(Data);
    }
}
