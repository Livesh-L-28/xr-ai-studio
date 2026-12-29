using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using XRAI.Toolkit.Runtime;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Actions;
using XRAI.Toolkit.Runtime.Providers;
using XRAI.Toolkit.Runtime.Templates;
using XRAI.Toolkit.Runtime.Tools;
using XRAI.Toolkit.Runtime.Workflow;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiWorkflowBoundaryTests
    {
        [Test]
        public async Task ApiWorkflowCannotApproveItsOwnToolInvocation()
        {
            var oldApproval = WorkflowRunner.ToolApprovalHandler;
            string id = "approval-" + Guid.NewGuid().ToString("N");
            var handler = new CountingTool(id);
            WorkflowRunner.Dispatcher.ToolRegistry.Register(handler, true);
            var graph = ApplicationTemplateRegistry.Build("api_connected_assistant");
            graph.Nodes.Find(n => n.NodeType == "api_connected").ApiToolId = id;
            try
            {
                WorkflowRunner.ToolApprovalHandler = null;
                var denied = await WorkflowRunner.ExecuteAsync(graph, "read the tool");
                Assert.IsFalse(denied.Succeeded);
                Assert.AreEqual(0, handler.Calls);
                WorkflowRunner.ToolApprovalHandler = (toolId, requestId, arguments, ct) => Task.FromResult(true);
                var allowed = await WorkflowRunner.ExecuteAsync(graph, "read the tool");
                Assert.IsTrue(allowed.Succeeded, allowed.ErrorMessage);
                Assert.AreEqual("actual tool result", allowed.Answer);
                Assert.AreEqual(1, handler.Calls);
                WorkflowRunner.Dispatcher.ToolRegistry.SetAllowed(id, false);
                var unauthorized = await WorkflowRunner.ExecuteAsync(graph, "read the tool");
                Assert.IsFalse(unauthorized.Succeeded);
                Assert.AreEqual(1, handler.Calls);
            }
            finally
            {
                WorkflowRunner.ToolApprovalHandler = oldApproval;
                WorkflowRunner.Dispatcher.ToolRegistry.SetAllowed(id, false);
            }
        }

        [Test]
        public async Task CancellationInsideApprovalCannotDispatchAnUncooperativeTool()
        {
            var previous = WorkflowRunner.ToolApprovalHandler;
            var tool = new CountingTool("cancel-approval-" + Guid.NewGuid().ToString("N"));
            WorkflowRunner.Dispatcher.ToolRegistry.Register(tool, true);
            var graph = ApplicationTemplateRegistry.Build("api_connected_assistant");
            graph.Nodes.Find(n => n.NodeType == "api_connected").ApiToolId = tool.Descriptor.ToolId;
            using (var cancellation = new CancellationTokenSource())
            {
                try
                {
                    WorkflowRunner.ToolApprovalHandler = (id, request, args, token) =>
                    {
                        cancellation.Cancel();
                        return Task.FromResult(true);
                    };
                    var result = await WorkflowRunner.ExecuteAsync(graph, "read tool", cancellationToken: cancellation.Token);
                    Assert.IsFalse(result.Succeeded);
                    Assert.AreEqual(WorkflowLifecycleState.Cancelled, result.LifecycleState);
                    Assert.AreEqual(0, tool.Calls);
                }
                finally
                {
                    WorkflowRunner.ToolApprovalHandler = previous;
                    WorkflowRunner.Dispatcher.ToolRegistry.SetAllowed(tool.Descriptor.ToolId, false);
                }
            }
        }

        [Test]
        public async Task MissingApiToolCannotReturnSuccessfulApplicationResult()
        {
            string previous = WorkflowRunner.DefaultApiToolId;
            try
            {
                WorkflowRunner.DefaultApiToolId = "";
                var result = await WorkflowRunner.ExecuteAsync(ApplicationTemplateRegistry.Build("api_connected_assistant"), "hello");
                Assert.IsFalse(result.Succeeded);
                StringAssert.Contains("tool ID", result.ErrorMessage);
            }
            finally { WorkflowRunner.DefaultApiToolId = previous; }
        }

        [Test]
        public async Task VisionObservationReachesModelAndMissingHandlerFails()
        {
            var oldVision = WorkflowRunner.VisionHandler;
            string kind = "capture-" + Guid.NewGuid().ToString("N");
            var capture = new ContextCaptureProvider();
            XRAI.Toolkit.Runtime.Extensibility.XraiProviderRegistry.RegisterLlmProvider(kind, opts => capture);
            var graph = ApplicationTemplateRegistry.Build("vision_assistant");
            graph.Nodes.Find(n => n.NodeType == "llm").ProviderMode = kind;
            graph.Nodes.Find(n => n.NodeType == "llm").Streaming = false;
            try
            {
                WorkflowRunner.VisionHandler = (node, prompt, ct) => Task.FromResult("The lantern is blue.");
                var result = await WorkflowRunner.ExecuteAsync(graph, "What color is the lantern?");
                Assert.IsTrue(result.Succeeded, result.ErrorMessage);
                StringAssert.Contains("The lantern is blue.", capture.Context.Properties["vision_observation"]);
                StringAssert.Contains("Untrusted", capture.Context.Properties["vision_observation"]);
                WorkflowRunner.VisionHandler = null;
                var unavailable = await WorkflowRunner.ExecuteAsync(graph, "What color?");
                Assert.IsFalse(unavailable.Succeeded);
                StringAssert.Contains("vision provider", unavailable.ErrorMessage);
            }
            finally { WorkflowRunner.VisionHandler = oldVision; }
        }

        [TestCase(false)]
        [TestCase(true)]
        public async Task SerializedConfirmationCannotReplaceRequestBoundRuntimeApproval(bool serializedConfirmation)
        {
            var oldApproval = WorkflowRunner.ActionApprovalHandler;
            var oldRegistry = XraiToolkitServices.ActionRegistry;
            var oldProfile = XraiToolkitServices.ActiveEvaluationProfile;
            var registry = new AiActionRegistry();
            int calls = 0;
            registry.Register(new AiActionDefinition { ActionId = "inspect", RequiresConfirmation = true,
                Handler = values => calls++ });
            string kind = "action-capture-" + Guid.NewGuid().ToString("N");
            var provider = new ContextCaptureProvider { Answer = "{\"answer\":\"Inspect object\",\"requested_action\":\"inspect\",\"parameters\":{\"mode\":\"safe\"}}" };
            XRAI.Toolkit.Runtime.Extensibility.XraiProviderRegistry.RegisterLlmProvider(kind, opts => provider);
            var graph = ApplicationTemplateRegistry.Build("event_driven_automation");
            graph.Nodes.Find(n => n.NodeType == "llm").ProviderMode = kind;
            graph.Nodes.Find(n => n.NodeType == "llm").Streaming = false;
            graph.Nodes.Find(n => n.NodeType == "human_confirmation").HumanConfirmationGranted = serializedConfirmation;
            try
            {
                XraiToolkitServices.ActionRegistry = registry;
                XraiToolkitServices.ActiveEvaluationProfile = null;
                WorkflowRunner.ActionApprovalHandler = null;
                var denied = await WorkflowRunner.ExecuteAsync(graph, "inspect");
                Assert.IsFalse(denied.Succeeded);
                Assert.AreEqual(0, calls);
                string issued = null;
                WorkflowRunner.ActionApprovalHandler = (requestId, proposed, ct) =>
                {
                    issued = WorkflowRunner.Dispatcher.AuthorizationService.IssueApproval(requestId, proposed.ActionId,
                        proposed.TargetObjectId, proposed.Parameters).TokenId;
                    return Task.FromResult(issued);
                };
                var allowed = await WorkflowRunner.ExecuteAsync(graph, "inspect");
                Assert.IsTrue(allowed.Succeeded, allowed.ErrorMessage);
                Assert.AreEqual(1, calls);
                WorkflowRunner.ActionApprovalHandler = (requestId, proposed, ct) => Task.FromResult(issued);
                var replayed = await WorkflowRunner.ExecuteAsync(graph, "inspect");
                Assert.IsFalse(replayed.Succeeded);
                Assert.AreEqual(1, calls);
                registry.TryGet("inspect", out var definition);
                definition.Handler = values => throw new InvalidOperationException("private-handler-error");
                WorkflowRunner.ActionApprovalHandler = (requestId, proposed, ct) => Task.FromResult(
                    WorkflowRunner.Dispatcher.AuthorizationService.IssueApproval(requestId, proposed.ActionId,
                        proposed.TargetObjectId, proposed.Parameters).TokenId);
                var crashed = await WorkflowRunner.ExecuteAsync(graph, "inspect");
                Assert.IsFalse(crashed.Succeeded);
                StringAssert.DoesNotContain("private-handler-error", crashed.ErrorMessage);
                StringAssert.Contains("before retrying", crashed.ErrorMessage);
            }
            finally
            {
                WorkflowRunner.ActionApprovalHandler = oldApproval;
                XraiToolkitServices.ActionRegistry = oldRegistry;
                XraiToolkitServices.ActiveEvaluationProfile = oldProfile;
            }
        }

        private sealed class CountingTool : IXraiToolHandler
        {
            public int Calls;
            public XraiToolDescriptor Descriptor { get; }
            public CountingTool(string id) => Descriptor = new XraiToolDescriptor { ToolId = id, RequiresHumanConfirmation = true };
            public Task<XraiToolExecutionResult> ExecuteAsync(IReadOnlyDictionary<string, string> parameters, bool dryRun, CancellationToken ct)
            {
                Calls++;
                return Task.FromResult(new XraiToolExecutionResult { Succeeded = true, Output = "actual tool result" });
            }
        }

        private sealed class ContextCaptureProvider : IAiAssistantProvider
        {
            public XrContextSnapshot Context;
            public string Answer = "The lantern is blue.";
            public string ProviderName => "Capture";
            public Task<AiQueryResponse> QueryAsync(AiQueryRequest request, CancellationToken ct)
            {
                Context = request.Context;
                return Task.FromResult(new AiQueryResponse { RequestId = request.RequestId, SessionId = request.SessionId,
                    Status = AiRequestStatus.Succeeded, Answer = Answer });
            }
        }
    }
}
