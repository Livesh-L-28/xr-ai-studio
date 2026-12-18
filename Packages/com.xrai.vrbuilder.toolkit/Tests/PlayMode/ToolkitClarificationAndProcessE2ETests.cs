using System.Collections;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using VRBuilder.Core;
using VRBuilder.Core.Configuration;
using VRBuilder.Core.Entities.Factories;
using XRAI.Toolkit.Runtime.Context;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Evaluation;
using XRAI.Toolkit.Runtime.Session;
using XRAI.Toolkit.VRBuilder;
using XRAI.Toolkit.VRBuilder.Behaviors;
using XRAI.Toolkit.VRBuilder.Conditions;

namespace XRAI.Toolkit.Tests.PlayMode
{
    public class ToolkitClarificationAndProcessE2ETests
    {
        private sealed class ClarificationFlowProvider : IAiAssistantProvider
        {
            public string ProviderName => "ClarificationFlowProvider";
            public int CallCount { get; private set; }

            public Task<AiQueryResponse> QueryAsync(AiQueryRequest request, CancellationToken cancellationToken)
            {
                CallCount++;
                bool hasTarget = request.Context != null && !string.IsNullOrWhiteSpace(request.Context.SelectedTargetId);
                if (!hasTarget)
                {
                    return Task.FromResult(new AiQueryResponse
                    {
                        ContractVersion = request.ContractVersion,
                        RequestId = request.RequestId,
                        SessionId = request.SessionId,
                        ContextId = request.Context?.ContextId,
                        Status = AiRequestStatus.ClarificationRequired,
                        ClarificationQuestion = "Which component are you asking about?",
                        InterpretedIntent = "missing_context_question",
                        ContextStatus = "incomplete",
                        ResponseOrigin = "clarification_test_provider"
                    });
                }

                return Task.FromResult(new AiQueryResponse
                {
                    ContractVersion = request.ContractVersion,
                    RequestId = request.RequestId,
                    SessionId = request.SessionId,
                    ContextId = request.Context.ContextId,
                    Status = AiRequestStatus.Succeeded,
                    Answer = $"Operate {request.Context.SelectedTargetId} safely.",
                    InterpretedIntent = "selected_button_question",
                    ContextStatus = "valid",
                    GuidanceActions = new List<AiGuidanceAction>
                    {
                        new AiGuidanceAction { ActionType = "HIGHLIGHT_BUTTON", TargetObjectId = request.Context.SelectedTargetId }
                    },
                    ResponseOrigin = "clarification_test_provider"
                });
            }
        }

        [SetUp]
        public void SetUp()
        {
            AiSessionManager.ResetAll();
            ContextManager.ResetAll();
            AiToolkitRuntimeRegistry.Provider = null;
            AiToolkitRuntimeRegistry.ContextProvider = null;
            AiToolkitRuntimeRegistry.ActiveEvaluationProfile = null;
        }

        [UnityTest]
        public IEnumerator FullClarificationWorkflow_RoutesClarificationThenCompletesWithUpdatedContext()
        {
            var prov = new ClarificationFlowProvider();
            var ctxMgr = new ContextManager();
            AiToolkitRuntimeRegistry.Provider = prov;
            AiToolkitRuntimeRegistry.ContextProvider = ctxMgr;
            AiToolkitRuntimeRegistry.ActiveEvaluationProfile = new EvaluationProfile
            {
                ProfileId = "clar-prof",
                Domain = "generic",
                AllowedActions = new List<string> { "HIGHLIGHT_BUTTON" },
                AllowedTargetObjects = new List<string> { "switch_a" }
            };

            // Step 1: Ambiguous query -> ClarificationRequired
            var ask1 = new AskAiAssistantBehavior("How do I use this?", "sess-clar-e2e");
            IStageProcess p1 = ask1.GetActivatingProcess();
            p1.Start();
            while (p1.Update().MoveNext()) yield return null;
            p1.End();

            var clarCond = new AiClarificationRequiredCondition("sess-clar-e2e");
            var succCond = new AiResponseSucceededCondition("sess-clar-e2e");
            IStageProcess cClar = clarCond.GetActiveProcess(); cClar.Start(); Assert.IsFalse(cClar.Update().MoveNext()); cClar.End();
            IStageProcess cSucc1 = succCond.GetActiveProcess(); cSucc1.Start(); Assert.IsTrue(cSucc1.Update().MoveNext()); cSucc1.End();
            Assert.IsTrue(clarCond.Data.IsCompleted);
            Assert.IsFalse(succCond.Data.IsCompleted);

            // Step 2: User supplies missing target -> Updated context -> Succeeded -> Approved -> ObservedState
            ctxMgr.SelectedTargetId = "switch_a";
            var ask2 = new AskAiAssistantBehavior("How do I use this?", "sess-clar-e2e");
            IStageProcess p2 = ask2.GetActivatingProcess();
            p2.Start();
            while (p2.Update().MoveNext()) yield return null;
            p2.End();

            IStageProcess cSucc2 = succCond.GetActiveProcess(); cSucc2.Start(); Assert.IsFalse(cSucc2.Update().MoveNext()); cSucc2.End();
            Assert.IsTrue(succCond.Data.IsCompleted);

            var eval = new EvaluateAiResponseBehavior("sess-clar-e2e", "HIGHLIGHT_BUTTON", "switch_a");
            IStageProcess pEv = eval.GetActivatingProcess(); pEv.Start(); while (pEv.Update().MoveNext()) yield return null; pEv.End();

            var appCond = new ApprovedActionCondition("sess-clar-e2e");
            IStageProcess cApp = appCond.GetActiveProcess(); cApp.Start(); Assert.IsFalse(cApp.Update().MoveNext()); cApp.End();
            Assert.IsTrue(appCond.Data.IsCompleted);

            ContextManager.RegisterObject(new SemanticObjectDescriptor
            {
                ObjectId = "switch_a",
                ObservedState = new Dictionary<string, string> { { "state", "on" } }
            });
            var obsCond = new ObservedStateValidationCondition("switch_a", "state", "on");
            IStageProcess cObs = obsCond.GetActiveProcess(); cObs.Start(); Assert.IsFalse(cObs.Update().MoveNext()); cObs.End();
            Assert.IsTrue(obsCond.Data.IsCompleted);
        }

        [UnityTest]
        public IEnumerator VRBuilderProcessGraph_ExecutesStepSequenceAndTransitions()
        {
            var cfgGo = new GameObject("PROCESS_CONFIGURATION");
            cfgGo.AddComponent<RuntimeConfigurator>();
            yield return null;

            AiToolkitRuntimeRegistry.Provider = new ClarificationFlowProvider();
            var ctxMgr = new ContextManager { SelectedTargetId = "switch_a" };
            AiToolkitRuntimeRegistry.ContextProvider = ctxMgr;

            IProcess proc = EntityFactory.CreateProcess("E2E Graph");
            IStep step1 = EntityFactory.CreateStep("Ask");
            step1.Data.Behaviors.Data.Behaviors.Add(new AskAiAssistantBehavior("How?", "sess-graph"));
            step1.Data.Transitions.Data.Transitions.Clear();
            ITransition t1 = EntityFactory.CreateTransition();
            t1.Data.Conditions.Add(new AiResponseSucceededCondition("sess-graph"));
            step1.Data.Transitions.Data.Transitions.Add(t1);
            proc.Data.FirstChapter.Data.FirstStep = step1;
            proc.Data.FirstChapter.Data.Steps.Add(step1);
            proc.Configure(new DefaultRuntimeConfiguration().Modes.CurrentMode);

            // Execute Step1 LifeCycle directly through VR Builder's ILifeCycle
            step1.LifeCycle.Activate();
            while (step1.LifeCycle.Stage != Stage.Active)
            {
                step1.Update();
                yield return null;
            }
            while (!t1.IsCompleted)
            {
                step1.Update();
                yield return null;
            }
            step1.LifeCycle.Deactivate();
            while (step1.LifeCycle.Stage != Stage.Inactive)
            {
                step1.Update();
                yield return null;
            }
            Assert.IsTrue(t1.IsCompleted);
            Object.Destroy(cfgGo);
        }
    }
}
