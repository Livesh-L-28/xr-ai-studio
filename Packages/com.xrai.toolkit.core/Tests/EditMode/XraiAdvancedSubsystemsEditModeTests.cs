using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using XRAI.Toolkit.Runtime.Actions;
using XRAI.Toolkit.Runtime.Agents;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Evaluation;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Providers;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiAdvancedSubsystemsEditModeTests
    {
        private sealed class StubProvider : IAiAssistantProvider
        {
            private readonly string _name;
            private readonly bool _succeed;
            private readonly Func<string, string> _transform;
            public StubProvider(string name, bool succeed, Func<string, string> transform = null)
            {
                _name = name;
                _succeed = succeed;
                _transform = transform;
            }
            public string ProviderName => _name;
            public Task<AiQueryResponse> QueryAsync(AiQueryRequest request, CancellationToken cancellationToken)
            {
                if (!_succeed)
                    return Task.FromResult(new AiQueryResponse { Status = AiRequestStatus.Failed, Error = new AiError { Code = "FAIL", Message = $"{_name} failed" } });
                string answer = _transform != null ? _transform(request.Question) : $"{_name}_ok";
                return Task.FromResult(new AiQueryResponse { Status = AiRequestStatus.Succeeded, Answer = answer });
            }
        }

        [Test]
        public void ActionRegistry_ExecuteAuthorized_EnforcesSingleUseTokenAndBlocksReplay()
        {
            int count = 0;
            var registry = new AiActionRegistry();
            registry.Register(new AiActionDefinition
            {
                ActionId = "toggle_valve",
                TargetObjectId = "valve-1",
                RequiresConfirmation = true,
                Handler = _ => count++
            });

            var auth = new ActionAuthorizationService();
            var proposed = new ProposedAction
            {
                ActionId = "toggle_valve",
                TargetObjectId = "valve-1",
                Parameters = new Dictionary<string, string> { { "pos", "open" } }
            };

            // Bypass without token must be rejected
            var bypass = registry.ExecuteAuthorized("req-10", proposed, null, auth, "");
            Assert.IsFalse(bypass.Executed);
            Assert.IsTrue(bypass.Rejected);
            Assert.AreEqual(0, count);

            // Valid token executes once
            var token = auth.IssueApproval("req-10", "toggle_valve", "valve-1", proposed.Parameters);
            var ok = registry.ExecuteAuthorized("req-10", proposed, null, auth, token.TokenId);
            Assert.IsTrue(ok.Executed);
            Assert.AreEqual(1, count);

            // Replay must be rejected
            var replay = registry.ExecuteAuthorized("req-10", proposed, null, auth, token.TokenId);
            Assert.IsFalse(replay.Executed);
            Assert.IsTrue(replay.Rejected);
            Assert.AreEqual(1, count);
        }

        [Test]
        public async Task LlmRouter_UsesFallbackWhenPrimaryFails()
        {
            var router = new LlmRouterAndFallbackService();
            router.AddProvider(new StubProvider("primary", false));
            router.AddProvider(new StubProvider("fallback", true));

            var res = await router.ExecuteWithFallbackAsync(new AiQueryRequest { Question = "hi" });
            Assert.AreEqual(AiRequestStatus.Succeeded, res.Response.Status);
            Assert.AreEqual("fallback", res.SelectedProviderName);
            Assert.IsTrue(res.UsedFallback);
            Assert.AreEqual(2, res.Attempts.Count);
        }

        [Test]
        public void HybridRrf_BoostsOverlapAndEnforcesThreshold()
        {
            var lex = new List<RankedEvidenceItem>
            {
                new RankedEvidenceItem { ChunkId = "c1", Content = "A", Source = "lexical" },
                new RankedEvidenceItem { ChunkId = "c2", Content = "B", Source = "lexical" }
            };
            var sem = new List<RankedEvidenceItem>
            {
                new RankedEvidenceItem { ChunkId = "c2", Content = "B", Source = "semantic" },
                new RankedEvidenceItem { ChunkId = "c3", Content = "C", Source = "semantic" }
            };

            var fused = HybridRetrievalAndRrfService.FuseReciprocalRank(lex, sem, rrfK: 60, topK: 3, minEvidenceScore: 0.02);
            Assert.IsTrue(fused.HasSufficientEvidence);
            Assert.AreEqual("c2", fused.Items[0].ChunkId);

            var empty = HybridRetrievalAndRrfService.FuseReciprocalRank(null, null);
            Assert.IsFalse(empty.HasSufficientEvidence);
        }

        [Test]
        public async Task MultiAgentOrchestrator_RunsSequentialPipelineWithTrace()
        {
            var orch = new MultiAgentOrchestrator { MaxSteps = 2 };
            orch.RegisterAgent(new AgentRoleSpec { AgentId = "planner", Role = "Planner", SystemInstruction = "Plan", Provider = new StubProvider("p1", true, _ => "step1") });
            orch.RegisterAgent(new AgentRoleSpec { AgentId = "writer", Role = "Writer", SystemInstruction = "Write", Provider = new StubProvider("p2", true, q => q.Contains("step1") ? "done" : "missing") });
            orch.RegisterAgent(new AgentRoleSpec { AgentId = "extra", Role = "Extra", SystemInstruction = "Skip", Provider = new StubProvider("p3", true) });

            var res = await orch.RunSequentialAsync("start", "sess-agent");
            Assert.IsTrue(res.Succeeded);
            Assert.AreEqual("done", res.FinalOutput);
            Assert.AreEqual(2, res.Trace.Count);
        }
    }
}
