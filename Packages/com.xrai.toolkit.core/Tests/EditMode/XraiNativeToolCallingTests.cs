using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Providers;
using XRAI.Toolkit.Runtime.Tools;
using XRAI.Toolkit.Runtime.Workflow;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiNativeToolCallingTests
    {
        private const string Schema = "{\"type\":\"object\",\"properties\":{\"object_id\":{\"type\":\"string\",\"enum\":[\"part-12\"]}},\"required\":[\"object_id\"],\"additionalProperties\":false}";
        private sealed class Tool : IXraiToolHandler
        {
            public int Executions;
            public XraiToolDescriptor Descriptor { get; } = new XraiToolDescriptor { ToolId = "inspect_object", RequiresHumanConfirmation = false, ParametersJsonSchema = Schema };
            public Func<CancellationToken, Task<XraiToolExecutionResult>> Run;
            public Task<XraiToolExecutionResult> ExecuteAsync(IReadOnlyDictionary<string, string> parameters, bool dryRun, CancellationToken token)
            {
                Executions++;
                Assert.AreEqual("part-12", parameters["object_id"]);
                return Run != null ? Run(token) : Task.FromResult(new XraiToolExecutionResult { Succeeded = true, Output = "Measured status: calibrated" });
            }
        }
        private sealed class Handler : HttpMessageHandler
        {
            public int Calls;
            public Func<HttpRequestMessage, int, Task<HttpResponseMessage>> Send;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Send(request, ++Calls);
        }
        private static NativeToolCallingPolicy Policy(XraiToolRegistry registry) => new NativeToolCallingPolicy
        {
            Registry = registry, Functions = new[] { new FunctionCallDefinition { Name = "inspect_object", Description = "Read the actual object state", ParametersJsonSchema = Schema } },
            MaxModelRounds = 4, MaxToolCalls = 3, ToolTimeoutSeconds = 2
        };
        private static LlmGenerationOptions Options(LlmProviderKind kind = LlmProviderKind.OpenAiCompatible)
            => new LlmGenerationOptions { ProviderKind = kind, EndpointUrl = "http://127.0.0.1:9999", Model = "tool-capable-model", TimeoutSeconds = 3 };
        private static HttpResponseMessage Response(JObject message, bool ollama, bool final = false)
        {
            var body = ollama ? new JObject { ["message"] = message, ["done"] = true, ["prompt_eval_count"] = 3, ["eval_count"] = 2 }
                : new JObject { ["choices"] = new JArray(new JObject { ["message"] = message, ["finish_reason"] = final ? "stop" : "tool_calls" }),
                    ["usage"] = new JObject { ["prompt_tokens"] = 3, ["completion_tokens"] = 2 } };
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body.ToString(Formatting.None)) };
        }
        private static JObject Call(bool ollama, JToken args = null, string name = "inspect_object", string id = "call-1")
            => new JObject { ["type"] = "function", ["id"] = id,
                ["function"] = new JObject { ["name"] = name,
                    ["arguments"] = args ?? (ollama ? (JToken)new JObject { ["object_id"] = "part-12" } : new JValue("{\"object_id\":\"part-12\"}")) } };
        private static JObject ToolMessage(params JObject[] calls) => new JObject { ["role"] = "assistant", ["content"] = "", ["tool_calls"] = new JArray(calls) };
        private static JObject Final() => new JObject { ["role"] = "assistant", ["content"] = "The object is calibrated." };

        [TestCase(LlmProviderKind.Ollama)]
        [TestCase(LlmProviderKind.OpenAiCompatible)]
        public async Task NativeLoop_AdvertisesSchemas_DispatchesRegistry_AndContinuesWithCorrelatedResult(LlmProviderKind kind)
        {
            bool ollama = kind == LlmProviderKind.Ollama;
            var tool = new Tool();
            var registry = new XraiToolRegistry(); registry.Register(tool, true);
            var handler = new Handler { Send = async (request, round) =>
            {
                Assert.AreEqual(ollama ? "/api/chat" : "/v1/chat/completions", request.RequestUri.AbsolutePath);
                var body = JObject.Parse(await request.Content.ReadAsStringAsync());
                Assert.IsFalse(body["stream"].Value<bool>());
                Assert.AreEqual("inspect_object", body.SelectToken("tools[0].function.name").Value<string>());
                Assert.AreEqual("object", body.SelectToken("tools[0].function.parameters.type").Value<string>());
                if (round == 1) return Response(ToolMessage(Call(ollama)), ollama);
                var messages = (JArray)body["messages"];
                Assert.AreEqual("assistant", messages[messages.Count - 2]["role"].Value<string>());
                var result = messages[messages.Count - 1];
                Assert.AreEqual("tool", result["role"].Value<string>());
                Assert.AreEqual(ollama ? "inspect_object" : "call-1", result[ollama ? "tool_name" : "tool_call_id"].Value<string>());
                StringAssert.Contains("calibrated", result["content"].Value<string>());
                return Response(Final(), ollama, true);
            } };
            using (var client = new HttpClient(handler))
            {
                var provider = new NativeToolCallingProvider(Options(kind), Policy(registry), client: client);
                var result = await provider.QueryAsync(new AiQueryRequest { RequestId = "request-1", Question = "Read the object state" }, CancellationToken.None);
                Assert.AreEqual(AiRequestStatus.Succeeded, result.Status);
                Assert.AreEqual(1, tool.Executions);
                Assert.AreEqual(2, handler.Calls);
                Assert.AreEqual(6, provider.LastPromptTokens);
                Assert.AreEqual(4, provider.LastCompletionTokens);
                Assert.AreEqual("request-1", registry.GetAuditLog()[0].RequestId);
            }
        }

        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public async Task RegistryAllowlistAndPerCallApproval_AreEnforced(bool allowed, bool approval)
        {
            var tool = new Tool(); tool.Descriptor.RequiresHumanConfirmation = true;
            var registry = new XraiToolRegistry(); registry.Register(tool, allowed);
            var policy = Policy(registry);
            int approvals = 0;
            policy.ApproveCallAsync = (toolId, requestId, args, token) => { approvals++; Assert.AreEqual("part-12", args["object_id"]); return Task.FromResult(approval); };
            var handler = new Handler { Send = (request, round) => Task.FromResult(Response(round == 1 ? ToolMessage(Call(false)) : Final(), false, round > 1)) };
            using (var client = new HttpClient(handler))
            {
                var result = await new NativeToolCallingProvider(Options(), policy, client: client).QueryAsync(new AiQueryRequest(), CancellationToken.None);
                bool succeeds = allowed && approval;
                Assert.AreEqual(succeeds ? AiRequestStatus.Succeeded : AiRequestStatus.Failed, result.Status);
                Assert.AreEqual(succeeds ? 1 : 0, tool.Executions);
                Assert.AreEqual(allowed ? 1 : 0, approvals);
                Assert.AreEqual(!succeeds, registry.GetAuditLog()[0].Rejected);
                if (!succeeds) Assert.AreEqual("TOOL_REJECTED", result.Error.Code);
            }
        }

        [Test]
        public async Task MissingApprovalCallback_CannotUseSerializedOrModelConfirmationFlags()
        {
            var tool = new Tool(); tool.Descriptor.RequiresHumanConfirmation = true;
            var registry = new XraiToolRegistry(); registry.Register(tool, true);
            var call = Call(false); call["humanConfirmed"] = true;
            var handler = new Handler { Send = (request, round) => Task.FromResult(Response(ToolMessage(call), false)) };
            using (var client = new HttpClient(handler))
            {
                var result = await new NativeToolCallingProvider(Options(), Policy(registry), client: client).QueryAsync(new AiQueryRequest(), CancellationToken.None);
                Assert.AreEqual("TOOL_REJECTED", result.Error.Code);
                Assert.AreEqual(0, tool.Executions);
                Assert.IsTrue(registry.GetAuditLog()[0].Rejected);
            }
        }

        [TestCase("{not-json}")]
        [TestCase("{\"object_id\":12}")]
        [TestCase("{\"object_id\":\"unregistered-object\"}")]
        [TestCase("{\"object_id\":\"part-12\",\"humanConfirmed\":true}")]
        [TestCase("{}")]
        public async Task MalformedOrSchemaInvalidArguments_NeverReachHandler(string args)
        {
            var tool = new Tool();
            var registry = new XraiToolRegistry(); registry.Register(tool, true);
            var handler = new Handler { Send = (request, round) => Task.FromResult(Response(ToolMessage(Call(false, new JValue(args))), false)) };
            using (var client = new HttpClient(handler))
            {
                var result = await new NativeToolCallingProvider(Options(), Policy(registry), client: client).QueryAsync(new AiQueryRequest(), CancellationToken.None);
                Assert.AreEqual("INVALID_TOOL_RESPONSE", result.Error.Code);
                Assert.AreEqual(0, tool.Executions);
                Assert.AreEqual(1, handler.Calls);
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        public async Task WholeBatch_IsRejectedBeforeEffects_ForUnadvertisedOrDuplicateCalls(bool unknownFunction)
        {
            var tool = new Tool();
            var registry = new XraiToolRegistry(); registry.Register(tool, true);
            var handler = new Handler { Send = (request, round) => Task.FromResult(Response(ToolMessage(Call(false), Call(false, name: unknownFunction ? "shell_execute" : "inspect_object", id: unknownFunction ? "call-2" : "call-1")), false)) };
            using (var client = new HttpClient(handler))
            {
                var result = await new NativeToolCallingProvider(Options(), Policy(registry), client: client).QueryAsync(new AiQueryRequest(), CancellationToken.None);
                Assert.AreEqual("INVALID_TOOL_CALL", result.Error.Code);
                Assert.AreEqual(0, tool.Executions);
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        public async Task RoundAndCallBudgets_StopBeforeUnauthorizedExtraEffects(bool roundLimit)
        {
            var tool = new Tool();
            var registry = new XraiToolRegistry(); registry.Register(tool, true);
            var policy = Policy(registry);
            if (roundLimit) policy.MaxModelRounds = 1;
            else policy.MaxToolCalls = 1;
            var handler = new Handler { Send = (request, round) => Task.FromResult(Response(roundLimit ? ToolMessage(Call(false)) : ToolMessage(Call(false), Call(false, id: "call-2")), false)) };
            using (var client = new HttpClient(handler))
            {
                var result = await new NativeToolCallingProvider(Options(), policy, client: client).QueryAsync(new AiQueryRequest(), CancellationToken.None);
                Assert.AreEqual("TOOL_BUDGET_EXCEEDED", result.Error.Code);
                Assert.AreEqual(0, tool.Executions);
            }
        }

        [Test]
        public async Task Deadline_DoesNotReplayAToolThatIgnoresCancellation()
        {
            var never = new TaskCompletionSource<XraiToolExecutionResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            var tool = new Tool { Run = _ => never.Task };
            var registry = new XraiToolRegistry(); registry.Register(tool, true);
            var options = Options(); options.TimeoutSeconds = 0.15f;
            var handler = new Handler { Send = (request, round) => Task.FromResult(Response(ToolMessage(Call(false)), false)) };
            using (var client = new HttpClient(handler))
            {
                var timer = Stopwatch.StartNew();
                var result = await new NativeToolCallingProvider(options, Policy(registry), client: client).QueryAsync(new AiQueryRequest(), CancellationToken.None);
                Assert.Less(timer.Elapsed.TotalSeconds, 2);
                Assert.AreEqual("TOOL_EXECUTION_UNCERTAIN", result.Error.Code);
                Assert.AreEqual(AiRequestStatus.Failed, result.Status);
                Assert.IsFalse(result.Error.IsRetryable);
                Assert.AreEqual(1, tool.Executions);
                never.TrySetResult(new XraiToolExecutionResult { Succeeded = true });
            }
        }

        [Test]
        public async Task UnityAction_RequiresHostContextBeforeDispatch()
        {
            var tool = new Tool(); tool.Descriptor.Kind = XraiToolKind.UnityAction;
            var registry = new XraiToolRegistry(); registry.Register(tool, true);
            var handler = new Handler { Send = (request, round) => Task.FromResult(Response(ToolMessage(Call(false)), false)) };
            using (var client = new HttpClient(handler))
            {
                var result = await new NativeToolCallingProvider(Options(), Policy(registry), client: client).QueryAsync(new AiQueryRequest(), CancellationToken.None);
                Assert.AreEqual("MISSING_HOST_CONTEXT", result.Error.Code);
                Assert.AreEqual(0, tool.Executions);
            }
        }

        private sealed class FileStateTool : IXraiToolHandler
        {
            private readonly string _path;
            public int Executions;
            public XraiToolDescriptor Descriptor { get; } = new XraiToolDescriptor
            {
                ToolId = "inspect_object", Description = "Read the actual measured state of object part-12.",
                ParametersJsonSchema = Schema, RequiresHumanConfirmation = false
            };
            public FileStateTool(string path) => _path = path;
            public Task<XraiToolExecutionResult> ExecuteAsync(IReadOnlyDictionary<string, string> parameters, bool dryRun, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                if (parameters == null || !parameters.TryGetValue("object_id", out string id) || id != "part-12" || dryRun)
                    return Task.FromResult(new XraiToolExecutionResult { Rejected = true, ErrorMessage = "Invalid object or dry run." });
                Executions++;
                return Task.FromResult(new XraiToolExecutionResult { Succeeded = true, Output = File.ReadAllText(_path) });
            }
        }

        [Test]
        [Category("LiveProvider")]
        public void OllamaNativeTools_ReadActualFile_AndUseItsResultInModelContinuation()
        {
            // Runs real local inference. An unavailable service/model is a failed live prerequisite,
            // never an ignored test or a substituted model response.
            Task.Run(async () =>
            {
                string path = Path.Combine(Path.GetTempPath(), "xrai-native-state-" + Guid.NewGuid().ToString("N") + ".txt");
                string state = "STATE_" + Guid.NewGuid().ToString("N");
                File.WriteAllText(path, state);
                try
                {
                    var tool = new FileStateTool(path);
                    var registry = new XraiToolRegistry(); registry.Register(tool, true);
                    var options = new LlmGenerationOptions
                    {
                        ProviderKind = LlmProviderKind.Ollama, EndpointUrl = "http://127.0.0.1:11434", Model = "qwen3:4b",
                        Temperature = 0, MaxTokens = 1024, ContextWindowTokens = 4096, TimeoutSeconds = 120,
                        DisableReasoning = true,
                        SystemPrompt = "You must call inspect_object with object_id part-12 exactly once to obtain its actual state. After receiving the tool response, return that exact state verbatim. Never invent a state or call the tool again."
                    };
                    var provider = new NativeToolCallingProvider(options, Policy(registry));
                    var timer = Stopwatch.StartNew();
                    var result = await provider.QueryAsync(new AiQueryRequest { Question = "Read object part-12 and report its exact current state." }, CancellationToken.None);
                    Assert.AreEqual(AiRequestStatus.Succeeded, result.Status, result.Error?.Code + ": " + result.Error?.Message);
                    Assert.AreEqual(1, tool.Executions, "Actual file tool must execute exactly once.");
                    StringAssert.Contains(state, result.Answer, "The model must use the unseen state learned from the actual tool result.");
                    Assert.AreEqual(1, registry.GetAuditLog().Count);
                    Assert.IsTrue(registry.GetAuditLog()[0].Succeeded);
                    Console.WriteLine("XRAI_LIVE_NATIVE_TOOL_EVIDENCE " + JsonConvert.SerializeObject(new
                    {
                        provider = "Ollama", model = options.Model, actual_tool_executions = tool.Executions,
                        tool_result_used = result.Answer.Contains(state), elapsed_seconds = timer.Elapsed.TotalSeconds,
                        prompt_tokens = provider.LastPromptTokens, completion_tokens = provider.LastCompletionTokens
                    }));
                }
                finally { if (File.Exists(path)) File.Delete(path); }
            }).GetAwaiter().GetResult();
        }

        [Test]
        public void WorkflowNativeTools_AreExplicitlyOptedIn_AndDoNotAuthorizeRegistryTools()
        {
            var node = new WorkflowNode { ProviderMode = "ollama", NativeToolCallingEnabled = true, NativeToolIds = new[] { "inspect_object" } };
            var previous = WorkflowRunner.GlobalToolRegistry;
            var registry = new XraiToolRegistry();
            var tool = new Tool(); registry.Register(tool, false);
            WorkflowRunner.GlobalToolRegistry = registry;
            try
            {
                Assert.IsInstanceOf<NativeToolCallingProvider>(WorkflowRunner.CreateProvider(node));
                Assert.AreEqual(0, tool.Executions);
                node.NativeToolCallingEnabled = false;
                Assert.IsInstanceOf<OllamaLlmProvider>(WorkflowRunner.CreateProvider(node));
            }
            finally { WorkflowRunner.GlobalToolRegistry = previous; }
        }
    }
}
