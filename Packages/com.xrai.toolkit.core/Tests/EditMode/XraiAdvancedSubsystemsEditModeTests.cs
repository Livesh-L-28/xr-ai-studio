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
using XRAI.Toolkit.Runtime.Workflow;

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
        public async Task LlmRouter_SelectsLowestCostEligibleProviderAndKeepsRankedFallback()
        {
            var dispatcher = new WorkflowRuntimeServiceDispatcher();
            dispatcher.LlmRouter.AddProvider(new StubProvider("premium", true), new LlmProviderRouteProfile
            {
                QualityScore = 5, CostPer1KTokens = 3, ExpectedLatencyMs = 800, TaskTypes = new List<string> { "chat" }
            });
            dispatcher.LlmRouter.AddProvider(new StubProvider("economy", true), new LlmProviderRouteProfile
            {
                QualityScore = 3, CostPer1KTokens = 0.1, ExpectedLatencyMs = 900, TaskTypes = new List<string> { "chat" }
            });

            var result = await dispatcher.ExecuteLlmAsync("route-test", new AiQueryRequest
            {
                Question = "Summarize this",
                Routing = new AiRoutingHints { TaskType = "chat", Objective = "lowestcost", MaximumCostPer1KTokens = 1 }
            });

            Assert.AreEqual("economy", result.SelectedProviderName);
            Assert.AreEqual(1, result.Attempts.Count);
        }

        [Test]
        public async Task LlmRouter_FiltersTaskAndRequiredCapabilitiesBeforeTryingProviders()
        {
            var router = new LlmRouterAndFallbackService();
            router.AddProvider(new StubProvider("text_only", true), new LlmProviderRouteProfile
            {
                SupportsVision = false, TaskTypes = new List<string> { "chat" }
            });
            router.AddProvider(new StubProvider("vision", true), new LlmProviderRouteProfile
            {
                SupportsVision = true, SupportsToolCalling = true, TaskTypes = new List<string> { "inspection" }
            });

            var result = await router.ExecuteWithFallbackAsync(new AiQueryRequest
            {
                Question = "Read the label",
                Routing = new AiRoutingHints { TaskType = "inspection", RequireVision = true, RequireToolCalling = true }
            });

            Assert.AreEqual(AiRequestStatus.Succeeded, result.Response.Status);
            Assert.AreEqual("vision", result.SelectedProviderName);
            Assert.AreEqual(1, result.Attempts.Count);
            Assert.AreEqual("ROUTE_NO_MATCH", (await router.ExecuteWithFallbackAsync(new AiQueryRequest
            {
                Question = "Translate",
                Routing = new AiRoutingHints { TaskType = "translation", RequireVision = true }
            })).Response.Error.Code);
        }

        [Test]
        public async Task LlmRouter_UsesDeclaredQualityObjectiveAndFallsBackInRankedOrder()
        {
            var router = new LlmRouterAndFallbackService();
            router.AddProvider(new StubProvider("quality_primary", false), new LlmProviderRouteProfile { QualityScore = 5 });
            router.AddProvider(new StubProvider("quality_fallback", true), new LlmProviderRouteProfile { QualityScore = 4 });
            router.AddProvider(new StubProvider("low_quality", true), new LlmProviderRouteProfile { QualityScore = 1 });

            var result = await router.ExecuteWithFallbackAsync(new AiQueryRequest
            {
                Question = "Explain",
                Routing = new AiRoutingHints { Objective = "HighestQuality", MinimumQuality = 1 }
            });

            Assert.AreEqual("quality_fallback", result.SelectedProviderName);
            Assert.IsTrue(result.UsedFallback);
            CollectionAssert.AreEqual(new[] { "quality_primary", "quality_fallback" },
                result.Attempts.ConvertAll(attempt => attempt.ProviderName));
        }

        [Test]
        public async Task SavedWorkflowNode_RoutesThroughSharedDispatcherAndRecordsSelectedProvider()
        {
            var previous = WorkflowRunner.GlobalLlmRouter;
            var router = new LlmRouterAndFallbackService();
            router.AddProvider(new StubProvider("high-cost", true), new LlmProviderRouteProfile { QualityScore = 5, CostPer1KTokens = 4 });
            router.AddProvider(new StubProvider("low-cost", true), new LlmProviderRouteProfile { QualityScore = 3, CostPer1KTokens = 0.2 });
            WorkflowRunner.GlobalLlmRouter = router;
            try
            {
                var graph = new WorkflowGraph { WorkflowName = "Route profile graph" };
                var input = new WorkflowNode { NodeType = "text_input", Title = "Question", SampleInputText = "Route this" };
                var llm = new WorkflowNode
                {
                    NodeType = "llm", Title = "Routed LLM", ProviderMode = "not-a-direct-provider",
                    EnableProviderRouting = true, RoutingObjective = LlmRoutingObjective.LowestCost,
                    RoutingTaskType = "chat", Streaming = false
                };
                graph.Nodes.Add(input);
                graph.Nodes.Add(llm);
                graph.Edges.Add(new WorkflowEdge { FromNodeId = input.NodeId, FromPortId = "text_out", ToNodeId = llm.NodeId, ToPortId = "query_in" });

                WorkflowExecutionResult result = await WorkflowRunner.ExecuteAsync(graph);

                Assert.IsTrue(result.Succeeded, result.ErrorMessage);
                Assert.AreEqual("low-cost", result.SelectedProviderName);
                Assert.IsFalse(result.UsedProviderFallback);
                Assert.AreEqual("low-cost_ok", result.Answer);
                StringAssert.Contains("Provider=low-cost", result.Traces.Find(trace => trace.NodeId == llm.NodeId).Details);
            }
            finally { WorkflowRunner.GlobalLlmRouter = previous; }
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

            var res = await orch.RunSequentialAsync("start", "sess-agent");
            Assert.IsTrue(res.Succeeded);
            Assert.AreEqual("done", res.FinalOutput);
            Assert.AreEqual(2, res.Trace.Count);
        }
    }
}
