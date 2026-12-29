using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using XRAI.Toolkit.Runtime;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Agents;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Templates;
using XRAI.Toolkit.Runtime.Tools;
using XRAI.Toolkit.Runtime.Workflow;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiThreeTemplatesE2ETests
    {
        private sealed class StubAgentProvider : IAiAssistantProvider
        {
            public string ProviderName => "stub_agent";
            public Task<AiQueryResponse> QueryAsync(AiQueryRequest request, CancellationToken cancellationToken) =>
                Task.FromResult(new AiQueryResponse { Status = AiRequestStatus.Succeeded, Answer = "multi_agent_final_output" });
        }

        private sealed class StubApiTool : IXraiToolHandler
        {
            public XraiToolDescriptor Descriptor { get; } = new XraiToolDescriptor
            {
                ToolId = "local_api_echo",
                DisplayName = "Local API Echo",
                Kind = XraiToolKind.RestApi,
                RequiresHumanConfirmation = false,
                IsAllowedByDefault = true
            };

            public Task<XraiToolExecutionResult> ExecuteAsync(IReadOnlyDictionary<string, string> parameters, bool dryRun, CancellationToken cancellationToken) =>
                Task.FromResult(new XraiToolExecutionResult { Succeeded = true, Output = "api_tool_response_ok" });
        }

        [Test]
        public async Task VisionAssistant_ExecutesVisionInputHandlerViaWorkflowRunner()
        {
            var prev = WorkflowRunner.VisionHandler;
            WorkflowRunner.VisionHandler = (node, prompt, ct) => Task.FromResult("Detected: valve_01 (0.94)");
            try
            {
                var graph = ApplicationTemplateRegistry.Build("vision_assistant");
                var res = await WorkflowRunner.ExecuteAsync(graph, "What is in front of me?");
                Assert.IsTrue(res.Succeeded, res.ErrorMessage);
                Assert.IsTrue(res.CapturedContextSummary.Contains("valve_01"));
                Assert.IsTrue(res.Traces.Exists(t => t.NodeTitle == "Vision Input" && t.Status == "Succeeded"));
            }
            finally
            {
                WorkflowRunner.VisionHandler = prev;
            }
        }

        [Test]
        public async Task MultiAgentAssistant_ExecutesViaWorkflowRunnerDispatcher()
        {
            var previousKnowledge = XraiToolkitServices.KnowledgeProvider;
            XraiToolkitServices.KnowledgeProvider = new InMemoryKnowledgeProvider(new[]
            {
                new KnowledgeEvidence { ChunkId = "inspection-plan", Provenance = "kb-agent", Content = "Plan inspection by checking the safety gauge first." }
            });
            var prev = WorkflowRunner.Dispatcher;
            var d = new WorkflowRuntimeServiceDispatcher();
            d.MultiAgent.RegisterAgent(new AgentRoleSpec { AgentId = "planner", Role = "Planner", SystemInstruction = "Plan", Provider = new StubAgentProvider() });
            WorkflowRunner.Dispatcher = d;
            try
            {
                var graph = ApplicationTemplateRegistry.Build("multi_agent_assistant");
                var res = await WorkflowRunner.ExecuteAsync(graph, "Plan inspection");
                Assert.IsTrue(res.Succeeded, res.ErrorMessage);
                Assert.AreEqual("multi_agent_final_output", res.Answer);
                Assert.IsTrue(res.Traces.Exists(t => t.NodeTitle == "Multi-Agent Orchestrator" && t.Status == "Succeeded"));
            }
            finally
            {
                WorkflowRunner.Dispatcher = prev;
                XraiToolkitServices.KnowledgeProvider = previousKnowledge;
            }
        }

        [Test]
        public async Task ApiConnectedAssistant_ExecutesPerNodeApiToolIdWithoutGlobalOverride()
        {
            var prevD = WorkflowRunner.Dispatcher;
            var prevTool = WorkflowRunner.DefaultApiToolId;
            var d = new WorkflowRuntimeServiceDispatcher();
            d.ToolRegistry.Register(new StubApiTool(), allowExecution: true);
            WorkflowRunner.Dispatcher = d;
            WorkflowRunner.DefaultApiToolId = string.Empty;
            try
            {
                var graph = ApplicationTemplateRegistry.Build("api_connected_assistant");
                var apiNode = graph.Nodes.Find(n => n.NodeType == "api_connected");
                apiNode.ApiToolId = "local_api_echo";
                var res = await WorkflowRunner.ExecuteAsync(graph, "Call API");
                Assert.IsTrue(res.Succeeded, res.ErrorMessage);
                Assert.AreEqual("api_tool_response_ok", res.Answer);
                Assert.IsTrue(res.Traces.Exists(t => t.NodeTitle == "API / MCP Tool" && t.Status == "Succeeded"));
            }
            finally
            {
                WorkflowRunner.Dispatcher = prevD;
                WorkflowRunner.DefaultApiToolId = prevTool;
            }
        }
    }
}
