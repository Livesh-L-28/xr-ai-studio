using System.Collections;
using System.Collections.Generic;
using System.Runtime.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using UnityEngine.Scripting;
using VRBuilder.Core;
using VRBuilder.Core.Attributes;
using VRBuilder.Core.Behaviors;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Evaluation;
using XRAI.Toolkit.Runtime.Session;

namespace XRAI.Toolkit.VRBuilder.Behaviors
{
    [DataContract(IsReference = true)]
    public class EvaluateAiResponseBehavior : Behavior<EvaluateAiResponseBehavior.EntityData>
    {
        [DisplayName("Evaluate AI Response")]
        [DataContract(IsReference = true)]
        public class EntityData : IBehaviorData
        {
            [DataMember] [DisplayName("Session ID")] public string SessionId { get; set; } = "default";
            [DataMember] [DisplayName("Proposed Action ID")] public string ProposedActionId { get; set; } = string.Empty;
            [DataMember] [DisplayName("Target Object ID")] public string TargetObjectId { get; set; } = string.Empty;
            public Metadata Metadata { get; set; }
            [IgnoreDataMember] public string Name => $"Evaluate AI Response ({SessionId})";
        }

        [JsonConstructor, Preserve]
        public EvaluateAiResponseBehavior() : this("default") { }
        public EvaluateAiResponseBehavior(string sessionId, string proposedActionId = "", string targetObjectId = "")
        {
            Data.SessionId = string.IsNullOrWhiteSpace(sessionId) ? "default" : sessionId;
            Data.ProposedActionId = proposedActionId ?? string.Empty;
            Data.TargetObjectId = targetObjectId ?? string.Empty;
        }

        private class ActivatingProcess : StageProcess<EntityData>
        {
            public ActivatingProcess(EntityData data) : base(data) { }
            public override void Start()
            {
                if (!AiSessionManager.TryGetSession(Data.SessionId, out AiSessionContext sess)) return;
                EvaluationProfile profile = AiToolkitRuntimeRegistry.ActiveEvaluationProfile ?? new EvaluationProfile();

                ActionValidationResult actionVal = !string.IsNullOrWhiteSpace(Data.ProposedActionId)
                    ? ActionGuardrailValidator.ValidateAction(new ProposedAction { ActionId = Data.ProposedActionId, TargetObjectId = Data.TargetObjectId }, profile)
                    : new ActionValidationResult(true, "NoAction");

                var runner = new EvaluationRunner();
                var tc = new EvaluationTestCase
                {
                    TestCaseId = sess.ActiveRequestId ?? "runtime_eval",
                    Domain = profile.Domain,
                    EvaluationMode = "runtime",
                    ExpectedResult = "Succeeded",
                    ProposedAction = !string.IsNullOrWhiteSpace(Data.ProposedActionId)
                        ? new ProposedAction { ActionId = Data.ProposedActionId, TargetObjectId = Data.TargetObjectId }
                        : null,
                    ObservedState = sess.LastContextSnapshot?.Properties != null
                        ? new Dictionary<string, string>(sess.LastContextSnapshot.Properties)
                        : new Dictionary<string, string>()
                };
                var evalReq = new AiQueryRequest
                {
                    RequestId = sess.ActiveRequestId ?? "runtime",
                    SessionId = Data.SessionId,
                    Context = sess.LastContextSnapshot
                };
                EvaluationResult evalRes = runner.EvaluateSingle(tc, profile, AiToolkitRuntimeRegistry.Provider?.ProviderName ?? "unknown", evalReq, sess.LastResponse);
                AiSessionManager.CommitEvaluationState(Data.SessionId, actionVal: actionVal, evalResult: evalRes);
            }
            public override IEnumerator Update() { yield break; }
            public override void End() { }
            public override void FastForward() { }
        }

        public override IStageProcess GetActivatingProcess() => new ActivatingProcess(Data);
    }

    [DataContract(IsReference = true)]
    public class EvaluateSopPreconditionsBehavior : Behavior<EvaluateSopPreconditionsBehavior.EntityData>
    {
        [DisplayName("Evaluate SOP Preconditions")]
        [DataContract(IsReference = true)]
        public class EntityData : IBehaviorData
        {
            [DataMember] [DisplayName("Session ID")] public string SessionId { get; set; } = "default";
            [DataMember] [DisplayName("SOP ID")] public string SopId { get; set; } = string.Empty;
            public Metadata Metadata { get; set; }
            [IgnoreDataMember] public string Name => $"Evaluate SOP ({SopId})";
        }

        [JsonConstructor, Preserve]
        public EvaluateSopPreconditionsBehavior() : this("default", "") { }
        public EvaluateSopPreconditionsBehavior(string sessionId, string sopId)
        {
            Data.SessionId = string.IsNullOrWhiteSpace(sessionId) ? "default" : sessionId;
            Data.SopId = sopId ?? string.Empty;
        }

        private class ActivatingProcess : StageProcess<EntityData>
        {
            private Task<SopPreconditionResult> _task;
            private CancellationTokenSource _cts;
            public ActivatingProcess(EntityData data) : base(data) { }

            public override void Start()
            {
                _cts = new CancellationTokenSource();
                AiSessionManager.TryGetSession(Data.SessionId, out AiSessionContext sess);
                IReadOnlyDictionary<string, string> obs = sess?.LastContextSnapshot?.Properties ?? new Dictionary<string, string>();
                ISopPreconditionEvaluator eval = AiToolkitRuntimeRegistry.SopEvaluator;
                if (eval != null)
                {
                    _task = eval.EvaluateAsync(Data.SopId, obs, _cts.Token);
                }
                else
                {
                    EvaluationProfile profile = AiToolkitRuntimeRegistry.ActiveEvaluationProfile ?? new EvaluationProfile();
                    _task = Task.FromResult(ActionGuardrailValidator.EvaluatePreconditions(Data.SopId, profile, obs));
                }
            }

            public override IEnumerator Update()
            {
                while (_task != null && !_task.IsCompleted) yield return null;
                if (_task != null && !_task.IsFaulted && !_task.IsCanceled)
                {
                    AiSessionManager.CommitEvaluationState(Data.SessionId, sopResult: _task.Result);
                }
            }

            public override void End() { _cts?.Cancel(); _cts?.Dispose(); _cts = null; }
            public override void FastForward() { _cts?.Cancel(); }
        }

        public override IStageProcess GetActivatingProcess() => new ActivatingProcess(Data);
    }
}
