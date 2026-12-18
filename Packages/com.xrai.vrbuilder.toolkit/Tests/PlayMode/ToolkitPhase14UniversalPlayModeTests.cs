using System.Collections;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using XRAI.Toolkit.Components;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Providers;

namespace XRAI.Toolkit.Tests.PlayMode
{
    public class ToolkitPhase14UniversalPlayModeTests
    {
        [UnityTest]
        public IEnumerator QuickAiAssistant_AndNpcController_ExecuteWithoutVrBuilder()
        {
            var go = new GameObject("QuickNpcDemo");
            var assistant = go.AddComponent<AiAssistantComponent>();
            assistant.ConfigureProvider(LlmProviderKind.Mock);
            var mem = go.AddComponent<AiMemoryComponent>();
            var npc = go.AddComponent<AiNpcControllerComponent>();

            string received = null;
            assistant.OnResponse.AddListener(ans => received = ans);

            Task<AiQueryResponse> t = assistant.AskAsync("Hello guide!");
            while (!t.IsCompleted) yield return null;

            Assert.AreEqual(AiRequestStatus.Succeeded, t.Result.Status);
            Assert.IsFalse(string.IsNullOrEmpty(received));
            Assert.IsNotNull(npc);
            Assert.GreaterOrEqual(mem.GetTurns().Count, 2);

            Object.Destroy(go);
        }

        [UnityTest]
        public IEnumerator ReliableAiExecutor_RejectsDestroyedTarget()
        {
            var go = new GameObject("TransientTarget");
            bool alive = true;
            var executor = new ReliableAiExecutor(1, 4);
            var delayedMock = new MockAiAssistantProvider(shouldFail: false, simulatedDelayMs: 60);

            Task<AiQueryResponse> t = executor.ExecuteAsync(delayedMock, new AiQueryRequest { Question = "Hi?" }, isTargetAlive: () => alive);
            Object.Destroy(go);
            alive = false;
            while (!t.IsCompleted) yield return null;

            Assert.AreEqual(AiRequestStatus.RejectedStale, t.Result.Status);
        }
    }
}
