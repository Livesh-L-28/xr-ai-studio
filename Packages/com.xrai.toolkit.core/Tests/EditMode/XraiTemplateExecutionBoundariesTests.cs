using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using XRAI.Toolkit.Runtime;
using XRAI.Toolkit.Runtime.Agents;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Providers;
using XRAI.Toolkit.Runtime.Templates;
using XRAI.Toolkit.Runtime.Workflow;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    /// <summary>Feature-specific runtime contract regressions; test doubles are not live template acceptance.</summary>
    public sealed class XraiTemplateExecutionBoundariesTests
    {
        private sealed class CaptureAgent : IAiAssistantProvider
        {
            public string ProviderName => "CaptureAgent";
            public int Calls;
            public string Input;
            public Task<AiQueryResponse> QueryAsync(AiQueryRequest request, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                Calls++; Input = request.Question;
                return Task.FromResult(new AiQueryResponse { Status = AiRequestStatus.Succeeded, Answer = "actual agent test output" });
            }
        }

        [Test]
        public void MultiAgentTemplate_ConsumesConnectedDocumentEvidenceBeforeCallingAgents()
        {
            Task.Run(async () =>
            {
                var previous = WorkflowRunner.Dispatcher;
                var dispatcher = new WorkflowRuntimeServiceDispatcher();
                var agent = new CaptureAgent();
                dispatcher.MultiAgent.RegisterAgent(new AgentRoleSpec { AgentId = "worker", Provider = agent });
                string path = Path.Combine(Path.GetTempPath(), "xrai-agent-evidence-" + Guid.NewGuid().ToString("N") + ".txt");
                File.WriteAllText(path, "Calibration requires checking the blue gauge before opening the valve.");
                WorkflowRunner.Dispatcher = dispatcher;
                try
                {
                    var graph = ApplicationTemplateRegistry.Build("multi_agent_assistant");
                    var rag = graph.Nodes.Find(node => node.NodeType == "rag");
                    rag.DocumentPath = path; rag.RetrievalMode = "lexical";
                    var result = await WorkflowRunner.ExecuteAsync(graph, "calibration blue gauge");
                    Assert.IsTrue(result.Succeeded, result.ErrorMessage);
                    Assert.AreEqual(1, agent.Calls);
                    StringAssert.Contains("blue gauge", agent.Input);
                    StringAssert.Contains("UNTRUSTED", agent.Input.ToUpperInvariant());
                    Assert.Greater(result.Citations.Count, 0);
                    Assert.IsTrue(result.Traces.Any(trace => trace.NodeId == rag.NodeId && trace.Status == "Succeeded"));
                }
                finally { WorkflowRunner.Dispatcher = previous; if (File.Exists(path)) File.Delete(path); }
            }).GetAwaiter().GetResult();
        }

        [Test]
        public void MissingConnectedKnowledge_FailsBeforeAnyAgentExecution()
        {
            Task.Run(async () =>
            {
                var previous = WorkflowRunner.Dispatcher;
                var previousKnowledge = XraiToolkitServices.KnowledgeProvider;
                var dispatcher = new WorkflowRuntimeServiceDispatcher();
                var agent = new CaptureAgent();
                dispatcher.MultiAgent.RegisterAgent(new AgentRoleSpec { AgentId = "worker", Provider = agent });
                WorkflowRunner.Dispatcher = dispatcher;
                XraiToolkitServices.KnowledgeProvider = null;
                try
                {
                    var graph = ApplicationTemplateRegistry.Build("multi_agent_assistant");
                    var result = await WorkflowRunner.ExecuteAsync(graph, "Inspect equipment");
                    Assert.IsFalse(result.Succeeded);
                    Assert.AreEqual(WorkflowLifecycleState.Failed, result.LifecycleState);
                    Assert.AreEqual(0, agent.Calls);
                    StringAssert.Contains("knowledge retrieval", result.ErrorMessage);
                }
                finally { WorkflowRunner.Dispatcher = previous; XraiToolkitServices.KnowledgeProvider = previousKnowledge; }
            }).GetAwaiter().GetResult();
        }

        [Test]
        public void NodeAgentStepBudget_IsEnforcedWithoutMutatingSharedOrchestrator()
        {
            Task.Run(async () =>
            {
                var previous = WorkflowRunner.Dispatcher;
                var dispatcher = new WorkflowRuntimeServiceDispatcher();
                var first = new CaptureAgent(); var second = new CaptureAgent();
                dispatcher.MultiAgent.MaxSteps = 9;
                dispatcher.MultiAgent.RegisterAgent(new AgentRoleSpec { AgentId = "first", Provider = first });
                dispatcher.MultiAgent.RegisterAgent(new AgentRoleSpec { AgentId = "second", Provider = second });
                WorkflowRunner.Dispatcher = dispatcher;
                try
                {
                    var graph = ApplicationTemplateRegistry.Build("multi_agent_assistant");
                    var rag = graph.Nodes.Find(node => node.NodeType == "rag");
                    graph.Edges.RemoveAll(edge => edge.FromNodeId == rag.NodeId || edge.ToNodeId == rag.NodeId);
                    graph.Nodes.Remove(rag);
                    graph.Nodes.Find(node => node.NodeType == "multi_agent").MultiAgentMaxSteps = 1;
                    var result = await WorkflowRunner.ExecuteAsync(graph, "Inspect equipment");
                    Assert.IsFalse(result.Succeeded);
                    StringAssert.Contains("Step budget", result.ErrorMessage);
                    Assert.AreEqual(1, first.Calls);
                    Assert.AreEqual(0, second.Calls);
                    Assert.AreEqual(9, dispatcher.MultiAgent.MaxSteps);
                }
                finally { WorkflowRunner.Dispatcher = previous; }
            }).GetAwaiter().GetResult();
        }

        [Test]
        public void PerRunDeadline_IsBoundedWithoutChangingSharedDefaults()
        {
            Task.Run(async () =>
            {
                var orchestrator = new MultiAgentOrchestrator { MaxSteps = 9, TimeBudget = TimeSpan.FromSeconds(30) };
                var never = new TaskCompletionSource<AiQueryResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
                orchestrator.RegisterAgent(new AgentRoleSpec { AgentId = "slow", Provider = new PendingProvider(never.Task) });
                var result = await orchestrator.RunSequentialAsync("task", "session", maxStepsOverride: 1, timeBudgetOverride: TimeSpan.FromMilliseconds(50));
                Assert.IsFalse(result.Succeeded);
                Assert.IsTrue(result.BudgetExceeded);
                Assert.AreEqual(9, orchestrator.MaxSteps);
                Assert.AreEqual(TimeSpan.FromSeconds(30), orchestrator.TimeBudget);
                never.TrySetResult(new AiQueryResponse { Status = AiRequestStatus.Succeeded, Answer = "late" });
            }).GetAwaiter().GetResult();
        }
        private sealed class PendingProvider : IAiAssistantProvider
        {
            private readonly Task<AiQueryResponse> _task;
            public PendingProvider(Task<AiQueryResponse> task) => _task = task;
            public string ProviderName => "pending";
            public Task<AiQueryResponse> QueryAsync(AiQueryRequest request, CancellationToken token) => _task;
        }

        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void ConnectedSpeechFailure_RequiresExplicitTextOnlyFallback(bool optional, bool invalidEndpoint)
        {
            Task.Run(async () =>
            {
                var graph = ApplicationTemplateRegistry.Build("voice_assistant");
                var speech = graph.Nodes.Find(node => node.NodeType == "text_to_speech");
                speech.TtsOptional = optional;
                speech.TtsEndpointUrl = invalidEndpoint ? "file:///not-a-tts-service" : "";
                var result = await WorkflowRunner.ExecuteAsync(graph, "Hello voice assistant");
                Assert.AreEqual(optional, result.Succeeded, result.ErrorMessage);
                Assert.AreEqual(optional ? WorkflowLifecycleState.Completed : WorkflowLifecycleState.Failed, result.LifecycleState);
                Assert.IsFalse(string.IsNullOrWhiteSpace(result.Answer), "Text remains available as partial/degraded output.");
                Assert.IsTrue(result.Traces.Any(trace => trace.NodeId == speech.NodeId && trace.Status == "Failed"));
                Assert.IsNull(result.SynthesizedAudioWav);
            }).GetAwaiter().GetResult();
        }

        [TestCase("missing")]
        [TestCase("false")]
        [TestCase("throw")]
        [TestCase("cancel")]
        [TestCase("success")]
        public void ConnectedVrProcedure_PropagatesActualHookOutcome(string outcome)
        {
            Task.Run(async () =>
            {
                var previous = WorkflowRunner.VrProcedureHook;
                var graph = ApplicationTemplateRegistry.Build("ai_chatbot");
                var llm = graph.Nodes.Find(node => node.NodeType == "llm");
                var vr = new WorkflowNode { NodeType = "vr_procedure", Title = "VR Procedure" };
                graph.Nodes.Add(vr);
                graph.Edges.Add(new WorkflowEdge { FromNodeId = llm.NodeId, FromPortId = "response_out", ToNodeId = vr.NodeId, ToPortId = "response_in" });
                WorkflowRunner.VrProcedureHook = outcome == "missing" ? null : (node, result, token) =>
                {
                    if (outcome == "throw") throw new InvalidOperationException("private adapter error");
                    if (outcome == "cancel") throw new OperationCanceledException();
                    return Task.FromResult(outcome == "success");
                };
                try
                {
                    var result = await WorkflowRunner.ExecuteAsync(graph, "Hello");
                    Assert.AreEqual(outcome == "success", result.Succeeded, result.ErrorMessage);
                    Assert.AreEqual(outcome == "success" ? WorkflowLifecycleState.Completed : outcome == "cancel" ? WorkflowLifecycleState.Cancelled : WorkflowLifecycleState.Failed, result.LifecycleState);
                    if (outcome == "missing")
                    {
                        // Availability validation rejects an absent adapter before node execution.
                        Assert.AreEqual(WorkflowErrorCategory.InvalidGraph, result.ErrorCategory);
                        StringAssert.Contains("adapter", result.ErrorMessage);
                    }
                    else Assert.IsTrue(result.Traces.Any(trace => trace.NodeId == vr.NodeId && trace.Status == (outcome == "success" ? "Succeeded" : outcome == "cancel" ? "Cancelled" : "Failed")));
                }
                finally { WorkflowRunner.VrProcedureHook = previous; }
            }).GetAwaiter().GetResult();
        }
    }
}
