using System;
using System.Collections.Generic;
using UnityEngine;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Evaluation;

namespace XRAI.Toolkit.Components
{
    [AddComponentMenu("XR AI Toolkit/AI Evaluator")]
    public class AiEvaluatorComponent : MonoBehaviour
    {
        [SerializeField] private string profileId = "quick-eval";
        [SerializeField] private List<string> allowedActions = new List<string>();
        [SerializeField] private List<string> allowedTargets = new List<string>();

        public EvaluationResult EvaluateAction(string actionId, string targetId, Dictionary<string, string> observedState = null)
        {
            var profile = new EvaluationProfile
            {
                ProfileId = profileId,
                AllowedActions = allowedActions,
                AllowedTargetObjects = allowedTargets
            };
            var tc = new EvaluationTestCase
            {
                TestCaseId = Guid.NewGuid().ToString("N").Substring(0, 8),
                ExpectedResult = "Succeeded",
                ProposedAction = new ProposedAction { ActionId = actionId, TargetObjectId = targetId },
                ObservedState = observedState ?? new Dictionary<string, string>()
            };
            return new EvaluationRunner().EvaluateSingle(tc, profile, "QuickEvaluator", new AiQueryRequest(), new AiQueryResponse { Status = AiRequestStatus.Succeeded, Answer = "OK" });
        }
    }
}
