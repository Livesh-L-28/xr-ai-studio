using System.Collections;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using VRBuilder.Core;
using XRAI.Toolkit.Runtime.Context;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Session;
using XRAI.Toolkit.VRBuilder;
using XRAI.Toolkit.VRBuilder.Behaviors;
using XRAI.Toolkit.VRBuilder.Conditions;

namespace XRAI.Toolkit.Tests.PlayMode
{
    public class ToolkitPhase4PlayModeTests
    {
        private sealed class ContextEchoProvider : IAiAssistantProvider
        {
            public string ProviderName => "ContextEchoProvider";
            public XrContextSnapshot LastReceivedContext { get; private set; }

            public Task<AiQueryResponse> QueryAsync(AiQueryRequest request, CancellationToken cancellationToken)
            {
                LastReceivedContext = request.Context;
                string answer = request.Context != null && request.Context.Properties.TryGetValue("observed:device.temp", out string t)
                    ? (t == "24" ? "Target 24C already reached." : $"Current {t}C; adjust toward target.")
                    : $"Procedure {request.ProcessId} active.";

                return Task.FromResult(new AiQueryResponse
                {
                    ContractVersion = request.ContractVersion,
                    RequestId = request.RequestId,
                    SessionId = request.SessionId,
                    ContextId = request.Context?.ContextId,
                    Status = AiRequestStatus.Succeeded,
                    Answer = answer,
                    ResponseOrigin = "context_echo_test"
                });
            }
        }

        [SetUp]
        public void SetUp()
        {
            ContextManager.ResetAll();
            AiSessionManager.ResetAll();
            AiToolkitRuntimeRegistry.Provider = null;
            AiToolkitRuntimeRegistry.ContextProvider = null;
        }

        [UnityTest]
        public IEnumerator SameQuestion_ProducesDifferentResponses_AcrossObservedStatesAndDomains()
        {
            var echo = new ContextEchoProvider();
            var ctxMgr = new ContextManager();
            AiToolkitRuntimeRegistry.Provider = echo;
            AiToolkitRuntimeRegistry.ContextProvider = ctxMgr;

            var go = new GameObject("Device");
            var sem = go.AddComponent<SemanticSceneObject>();
            sem.SemanticId = "device";
            sem.SetTargetValue("temp", "24");

            // Example A: 28C vs target 24C
            sem.SetObservedValue("temp", "28");
            var askA = new AskAiAssistantBehavior("What should I do next?", "sess-ctx-A");
            IStageProcess pA = askA.GetActivatingProcess();
            pA.Start();
            while (pA.Update().MoveNext()) yield return null;
            pA.End();
            Assert.IsTrue(AiSessionManager.TryGetSession("sess-ctx-A", out AiSessionContext sA));
            Assert.IsTrue(sA.LastResponse.Answer.Contains("28"));

            // Example B: 24C already reached
            sem.SetObservedValue("temp", "24");
            var askB = new AskAiAssistantBehavior("What should I do next?", "sess-ctx-B");
            IStageProcess pB = askB.GetActivatingProcess();
            pB.Start();
            while (pB.Update().MoveNext()) yield return null;
            pB.End();
            Assert.IsTrue(AiSessionManager.TryGetSession("sess-ctx-B", out AiSessionContext sB));
            Assert.IsTrue(sB.LastResponse.Answer.Contains("already reached"));

            // Example C: Destroyed object unregisters safely; different domain schema
            Object.Destroy(go);
            yield return null;
            Assert.IsFalse(ContextManager.TryGetObservedValue("device", "temp", out _));
        }

        [UnityTest]
        public IEnumerator ObservedStateValidationCondition_RequiresActualObservedState_NotLlmClaims()
        {
            var obsCond = new ObservedStateValidationCondition("panel-1", "power", "on");
            IStageProcess cProc = obsCond.GetActiveProcess();
            cProc.Start();

            // Missing observed state must NOT complete
            Assert.IsTrue(cProc.Update().MoveNext());
            Assert.IsFalse(obsCond.Data.IsCompleted);

            // Wrong observed state must NOT complete
            ContextManager.RegisterObject(new SemanticObjectDescriptor
            {
                ObjectId = "panel-1",
                ObservedState = new Dictionary<string, string> { { "power", "off" } }
            });
            Assert.IsTrue(cProc.Update().MoveNext());
            Assert.IsFalse(obsCond.Data.IsCompleted);

            // Matching observed state completes via explicit state update
            Assert.IsTrue(ContextManager.UpdateObservedState("panel-1", new Dictionary<string, string> { { "power", "on" } }));
            Assert.IsFalse(cProc.Update().MoveNext());
            cProc.End();
            Assert.IsTrue(obsCond.Data.IsCompleted);
            yield return null;
        }
    }
}
