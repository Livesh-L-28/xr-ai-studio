using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using XRAI.Toolkit.Runtime.Actions;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Evaluation;

namespace XRAI.Toolkit.Components
{
    [AddComponentMenu("XR AI Toolkit/AI Action Controller")]
    public class AiActionControllerComponent : MonoBehaviour
    {
        [Serializable]
        public sealed class InspectorActionBinding
        {
            public string actionId = "toggle_power";
            public string description = "Toggle equipment power";
            public string targetObjectId = "equip_panel";
            public bool requiresConfirmation = false;
            public UnityEvent onExecute = new UnityEvent();
        }

        [SerializeField] private List<InspectorActionBinding> approvedActions = new List<InspectorActionBinding>();
        private readonly AiActionRegistry _registry = new AiActionRegistry();

        private void Awake() => RebuildRegistry();

        public void RebuildRegistry()
        {
            foreach (InspectorActionBinding b in approvedActions)
            {
                if (b == null || string.IsNullOrWhiteSpace(b.actionId)) continue;
                _registry.Register(new AiActionDefinition
                {
                    ActionId = b.actionId,
                    Description = b.description,
                    TargetObjectId = b.targetObjectId,
                    RequiresConfirmation = b.requiresConfirmation,
                    Handler = _ => b.onExecute?.Invoke()
                });
            }
        }

        public AiActionExecutionResult ExecuteApprovedAction(string actionId, string targetId, EvaluationProfile profile = null, bool confirmed = false)
        {
            RebuildRegistry();
            return _registry.Execute(new ProposedAction { ActionId = actionId, TargetObjectId = targetId }, profile, null, confirmed);
        }
    }
}
