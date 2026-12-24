using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using XRAI.Toolkit.Runtime.Agents;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Workflow;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiUnifiedDispatcherTests
    {
        private sealed class OkProvider : IAiAssistantProvider
        {
            public string ProviderName => "ok_stub";
            public Task<AiQueryResponse> QueryAsync(AiQueryRequest request, CancellationToken cancellationToken) =>
                Task.FromResult(new AiQueryResponse { Status = AiRequestStatus.Succeeded, Answer = "ok" });
        }

        [Test]
        public async Task Dispatcher_ExecutesLlmRagAgentsMemoryAndRedaction()
        {
            var d = new WorkflowRuntimeServiceDispatcher();
            d.LlmRouter.AddProvider(new OkProvider());
            d.MultiAgent.RegisterAgent(new AgentRoleSpec { AgentId = "a1", Role = "Worker", Provider = new OkProvider() });
            d.Supervisor.RegisterSpecialist(new AgentRoleSpec { AgentId = "s1", Role = "Spec", Provider = new OkProvider() });

            var llm = await d.ExecuteLlmAsync("r1", new AiQueryRequest { Question = "hi" });
            Assert.AreEqual(AiRequestStatus.Succeeded, llm.Response.Status);
            Assert.AreEqual(1, d.CostTracker.GetRecords().Count);

            var rag = d.ExecuteHybridRag("valve", new[] { new RankedEvidenceItem { ChunkId = "c1", Content = "valve check" } }, null);
            Assert.IsTrue(rag.HasSufficientEvidence);

            var ma = await d.ExecuteMultiAgentAsync("task", "sess-a");
            Assert.IsTrue(ma.Succeeded);

            var sup = await d.ExecuteSupervisorAsync("s1", "task", "sess-b");
            Assert.IsTrue(sup.Succeeded);

            d.Memory.AddEpisode("sess-a", "evt", "did something");
            Assert.AreEqual(1, d.Memory.GetEpisodes("sess-a").Count);
            Assert.AreEqual(0, d.Memory.GetEpisodes("sess-b").Count);

            string clean = d.SanitizeTrace("email=user@example.com");
            Assert.IsFalse(clean.Contains("user@example.com"));

            d.UserProfiles.Upsert(new XRAI.Toolkit.Runtime.Memory.UserProfileRecord { UserId = "u1", DisplayName = "Alex" });
            Assert.IsTrue(d.UserProfiles.TryGet("u1", out _));

            d.SpeechInterruption.NotifyPlaybackStarted();
            Assert.IsTrue(d.SpeechInterruption.NotifyUserSpeechDetected());

            d.DeploymentPolicy = XRAI.Toolkit.Runtime.Configuration.DeploymentPolicyConfig.CreateDefault(XRAI.Toolkit.Runtime.Configuration.ReleaseStageKind.Production);
            Assert.IsFalse(d.DeploymentPolicy.AllowMockProvider);
        }
    }
}
