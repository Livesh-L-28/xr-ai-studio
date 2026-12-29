using System;
using System.IO;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Net;
using System.Net.Sockets;
using System.Text;
using NUnit.Framework;
using XRAI.Toolkit.Runtime;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Memory;
using XRAI.Toolkit.Runtime.Agents;
using XRAI.Toolkit.Runtime.Actions;
using XRAI.Toolkit.Runtime.Evaluation;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Context;
using XRAI.Toolkit.Runtime.Templates;
using XRAI.Toolkit.Runtime.Tools;
using XRAI.Toolkit.Runtime.Workflow;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiThreeTemplatesE2ETests
    {
        [Test]
        public async Task VoiceAssistantTemplate_ExecutesSpeechAndExplicitTextFallback()
        {
            var portProbe = new TcpListener(IPAddress.Loopback, 0);
            portProbe.Start();
            int port = ((IPEndPoint)portProbe.LocalEndpoint).Port;
            portProbe.Stop();

            byte[] wav = XRAI.Toolkit.Runtime.Voice.WavUtility.EncodePcm16Wav(new[] { 0.1f, -0.1f, 0.2f, -0.2f }, 1, 16000);
            using (var listener = new HttpListener())
            {
                listener.Prefixes.Add("http://127.0.0.1:" + port + "/");
                listener.Start();
                var stop = new CancellationTokenSource();
                Task server = Task.Run(async () =>
                {
                    while (!stop.IsCancellationRequested)
                    {
                        try
                        {
                            HttpListenerContext context = await listener.GetContextAsync();
                            if (context.Request.Url.AbsolutePath == "/stt")
                            {
                                byte[] json = Encoding.UTF8.GetBytes("{\"text\":\"check the blue gauge\"}");
                                context.Response.ContentType = "application/json";
                                await context.Response.OutputStream.WriteAsync(json, 0, json.Length);
                            }
                            else if (context.Request.Url.AbsolutePath == "/tts")
                            {
                                context.Response.ContentType = "audio/wav";
                                await context.Response.OutputStream.WriteAsync(wav, 0, wav.Length);
                            }
                            else context.Response.StatusCode = 404;
                            context.Response.Close();
                        }
                        catch { break; }
                    }
                });

                try
                {
                    WorkflowGraph graph = ApplicationTemplateRegistry.Build("voice_assistant");
                    WorkflowNode stt = graph.Nodes.Find(node => node.NodeType == "speech_to_text");
                    WorkflowNode tts = graph.Nodes.Find(node => node.NodeType == "text_to_speech");
                    Assert.IsNotNull(stt);
                    Assert.IsNotNull(tts);
                    stt.SttEndpointUrl = "http://127.0.0.1:" + port + "/stt";
                    tts.TtsEndpointUrl = "http://127.0.0.1:" + port + "/tts";
                    tts.TtsOptional = false;

                    WorkflowExecutionResult text = await WorkflowRunner.ExecuteAsync(graph, "Please explain the inspection.");
                    Assert.IsTrue(text.Succeeded, text.ErrorMessage);
                    Assert.IsNotEmpty(text.Answer);
                    Assert.IsTrue(text.Traces.Exists(trace => trace.NodeTitle == "Chat Output" && trace.Status == "Succeeded"));

                    WorkflowExecutionResult speech = await WorkflowRunner.ExecuteAsync(graph, audioOverrideWav: wav);
                    Assert.IsTrue(speech.Succeeded, speech.ErrorMessage);
                    Assert.AreEqual("check the blue gauge", speech.SubmittedQuestion);
                    Assert.IsNotEmpty(speech.Answer);
                    Assert.IsNotEmpty(speech.SynthesizedAudioWav);
                    Assert.IsTrue(speech.Traces.Exists(trace => trace.NodeTitle == "Speech to Text" && trace.Status == "Succeeded"));
                    Assert.IsTrue(speech.Traces.Exists(trace => trace.NodeTitle == "Text to Speech" && trace.Status == "Succeeded"));
                    Assert.IsTrue(speech.Traces.Exists(trace => trace.NodeTitle == "Audio Output" && trace.Status == "Ready"));
                }
                finally
                {
                    stop.Cancel();
                    listener.Stop();
                    try { await server; } catch { }
                }
            }
        }

        private sealed class StubAgentProvider : IAiAssistantProvider
        {
            public string ProviderName => "stub_agent";
            public Task<AiQueryResponse> QueryAsync(AiQueryRequest request, CancellationToken cancellationToken) =>
                Task.FromResult(new AiQueryResponse { Status = AiRequestStatus.Succeeded, Answer = "multi_agent_final_output" });
        }

        private sealed class VisionGroundedProvider : IAiAssistantProvider
        {
            public string ProviderName => "vision_grounded_test";
            public string ObservedContext { get; private set; }
            public Task<AiQueryResponse> QueryAsync(AiQueryRequest request, CancellationToken cancellationToken)
            {
                string observation = null;
                if (request.Context?.Properties != null)
                    request.Context.Properties.TryGetValue("vision_observation", out observation);
                ObservedContext = observation;
                return Task.FromResult(new AiQueryResponse
                {
                    Status = AiRequestStatus.Succeeded,
                    Answer = !string.IsNullOrWhiteSpace(ObservedContext) && ObservedContext.IndexOf("green valve", StringComparison.OrdinalIgnoreCase) >= 0
                        ? "The image shows the green valve." : "The image did not provide the requested valve color."
                });
            }
        }

        private sealed class MemoryInspectingProvider : IAiAssistantProvider
        {
            public string ProviderName => "template_memory_test";
            public string SecondRequestHistory;
            public string RegisteredSceneObjects;
            public string ConfiguredSystemPrompt;
            private int _calls;
            public Task<AiQueryResponse> QueryAsync(AiQueryRequest request, CancellationToken cancellationToken)
            {
                _calls++;
                if (_calls == 2 && request.Context?.Properties != null)
                {
                    request.Context.Properties.TryGetValue("conversation_history", out SecondRequestHistory);
                    request.Context.Properties.TryGetValue("registered_objects", out RegisteredSceneObjects);
                }
                return Task.FromResult(new AiQueryResponse
                {
                    Status = AiRequestStatus.Succeeded,
                    Answer = "Remembered response to: " + request.Question
                });
            }
        }

        [Test]
        public async Task ChatbotAndNpcTemplates_ReloadPriorTurnsIntoConfiguredProviderContext()
        {
            foreach (string templateId in new[] { "ai_chatbot", "intelligent_npc" })
            {
                string session = "template-memory-" + templateId + "-" + Guid.NewGuid().ToString("N");
                string providerId = "template-memory-provider-" + Guid.NewGuid().ToString("N");
                var provider = new MemoryInspectingProvider();
                XRAI.Toolkit.Runtime.Extensibility.XraiProviderRegistry.RegisterLlmProvider(providerId, options =>
                {
                    provider.ConfiguredSystemPrompt = options.SystemPrompt;
                    return provider;
                });
                WorkflowGraph graph = ApplicationTemplateRegistry.Build(templateId);
                WorkflowNode llm = graph.Nodes.Find(node => node.NodeType == "llm");
                WorkflowNode memory = graph.Nodes.Find(node => node.NodeType == "memory");
                Assert.IsNotNull(memory, templateId);
                string sceneObjectId = "npc-zone-" + Guid.NewGuid().ToString("N");
                if (templateId == "intelligent_npc")
                    Assert.IsTrue(ContextManager.RegisterObject(new SemanticObjectDescriptor { ObjectId = sceneObjectId, DisplayName = "Guide Zone" }));
                llm.ProviderMode = providerId;
                memory.SessionId = session;
                memory.MemoryEnabled = true;
                SessionMemoryStore.ClearSession(session);
                try
                {
                    WorkflowExecutionResult first = await WorkflowRunner.ExecuteAsync(graph, "My avatar name is River.");
                    Assert.IsTrue(first.Succeeded, templateId + ": " + first.ErrorMessage);
                    WorkflowExecutionResult second = await WorkflowRunner.ExecuteAsync(graph, "What is my avatar name?");
                    Assert.IsTrue(second.Succeeded, templateId + ": " + second.ErrorMessage);
                    Assert.IsNotEmpty(provider.SecondRequestHistory, templateId + " did not send prior turns to the provider.");
                    StringAssert.Contains("My avatar name is River.", provider.SecondRequestHistory, templateId);
                    StringAssert.Contains("Remembered response to:", provider.SecondRequestHistory, templateId);
                    if (templateId == "intelligent_npc")
                    {
                        StringAssert.Contains(sceneObjectId, provider.RegisteredSceneObjects);
                        StringAssert.Contains("friendly, knowledgeable virtual guide", provider.ConfiguredSystemPrompt);
                        Assert.IsTrue(second.Traces.Exists(trace => trace.NodeTitle == "NPC Scene Context" && trace.Status == "Succeeded"));
                    }
                    int retainedTurns = SessionMemoryStore.GetTurns(session).Count;
                    WorkflowGraph missingProvider = ApplicationTemplateRegistry.Build(templateId);
                    missingProvider.Nodes.Find(node => node.NodeType == "llm").ProviderMode = "unavailable-provider-" + Guid.NewGuid().ToString("N");
                    WorkflowNode missingProviderMemory = missingProvider.Nodes.Find(node => node.NodeType == "memory");
                    missingProviderMemory.SessionId = session;
                    missingProviderMemory.MemoryEnabled = true;
                    WorkflowExecutionResult failure = await WorkflowRunner.ExecuteAsync(missingProvider, "This must fail closed.");
                    Assert.IsFalse(failure.Succeeded, templateId + " silently accepted a missing required model provider.");
                    StringAssert.Contains("Unsupported LLM provider mode", failure.ErrorMessage, templateId);
                    Assert.AreEqual(retainedTurns, SessionMemoryStore.GetTurns(session).Count, templateId + " wrote a success turn after provider failure.");
                }
                finally
                {
                    SessionMemoryStore.ClearSession(session);
                    if (templateId == "intelligent_npc") ContextManager.UnregisterObject(sceneObjectId);
                }
            }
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
            string providerId = "vision-acceptance-" + Guid.NewGuid().ToString("N");
            var provider = new VisionGroundedProvider();
            XRAI.Toolkit.Runtime.Extensibility.XraiProviderRegistry.RegisterLlmProvider(providerId, _ => provider);
            WorkflowRunner.VisionHandler = (node, prompt, ct) => Task.FromResult("Detected: green valve_01 (0.94)");
            try
            {
                var graph = ApplicationTemplateRegistry.Build("vision_assistant");
                graph.Nodes.Find(node => node.NodeType == "llm").ProviderMode = providerId;
                var res = await WorkflowRunner.ExecuteAsync(graph, "What color is the valve in front of me?");
                Assert.IsTrue(res.Succeeded, res.ErrorMessage);
                Assert.IsTrue(res.CapturedContextSummary.Contains("valve_01"));
                StringAssert.Contains("green valve", provider.ObservedContext);
                Assert.AreEqual("The image shows the green valve.", res.Answer, "The model response must use the supplied visual fact.");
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

        [Test]
        public async Task SevenAdditionalTemplates_ExecuteWithRealOllamaAndLocalLexicalKnowledge()
        {
            string endpoint = "http://127.0.0.1:11434";
            try
            {
                using (var client = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(2) })
                    if (!client.GetStringAsync(endpoint + "/api/tags").GetAwaiter().GetResult().Contains("qwen3:4b")) Assert.Ignore("Ollama qwen3:4b is not installed.");
            }
            catch (Exception) { Assert.Ignore("Local Ollama is unavailable; live template acceptance cannot run."); }

            string document = Path.Combine(Path.GetTempPath(), "xrai-template-runtime-" + Guid.NewGuid().ToString("N") + ".txt");
            File.WriteAllText(document, "Safe valve inspection starts by isolating pressure and checking the blue gauge before opening the panel.");
            var previousKnowledge = XraiToolkitServices.KnowledgeProvider;
            string[] templateIds = { "ai_chatbot", "document_assistant", "intelligent_npc", "equipment_troubleshooting", "ai_tutor", "ar_object_assistant", "scene_voice_knowledge_assistant" };
            var registeredSceneObjects = new List<string>();
            try
            {
                foreach (string templateId in templateIds)
                {
                    WorkflowGraph graph = ApplicationTemplateRegistry.Build(templateId);
                    foreach (WorkflowNode llm in graph.Nodes.FindAll(node => node.NodeType == "llm"))
                    {
                        llm.ProviderMode = "ollama";
                        llm.Model = "qwen3:4b";
                        llm.EndpointUrl = "http://127.0.0.1:11434";
                        llm.SystemPrompt = "Answer concisely. Use the supplied retrieved evidence when available.";
                        llm.Streaming = false;
                        llm.TimeoutSeconds = 60f;
                        llm.MaxTokens = 256;
                        llm.ContextWindowTokens = 2048;
                    }
                    foreach (WorkflowNode input in graph.Nodes.FindAll(node => node.NodeType == "text_input"))
                        input.SampleInputText = "What must be checked before opening the valve panel?";
                    foreach (WorkflowNode rag in graph.Nodes.FindAll(node => node.NodeType == "rag"))
                    {
                        rag.DocumentPath = document;
                        rag.RetrievalMode = "lexical";
                        rag.KnowledgeBaseId = "kb-template-" + templateId;
                    }
                    foreach (WorkflowNode tts in graph.Nodes.FindAll(node => node.NodeType == "text_to_speech"))
                        tts.TtsOptional = true;
                    foreach (WorkflowNode memory in graph.Nodes.FindAll(node => node.NodeType == "memory"))
                        memory.SessionId = "template-" + templateId;
                    WorkflowNode sceneContext = graph.Nodes.Find(node => node.NodeType == "scene_context");
                    var templateSceneObjects = new List<string>();
                    if (sceneContext != null)
                    {
                        int objectCount = templateId == "equipment_troubleshooting" ? 2 : 1;
                        for (int index = 0; index < objectCount; index++)
                        {
                            string objectId = "scene-" + templateId + "-" + index + "-" + Guid.NewGuid().ToString("N");
                            registeredSceneObjects.Add(objectId);
                            templateSceneObjects.Add(objectId);
                            Assert.IsTrue(ContextManager.RegisterObject(new SemanticObjectDescriptor
                            {
                                ObjectId = objectId,
                                ObjectType = templateId == "equipment_troubleshooting" ? (index == 0 ? "hydraulic_press" : "centrifugal_pump") : templateId,
                                DisplayName = templateId + " Acceptance Object " + index,
                                ObservedState = new Dictionary<string, string> { { "pressure", index == 0 ? "isolated" : "zero" }, { "status", "ready" } }
                            }));
                            if (index == 0) sceneContext.TargetObjectId = objectId;
                        }
                    }

                    WorkflowExecutionResult result = await WorkflowRunner.ExecuteAsync(graph,
                        "What must be checked before opening the valve panel?");
                    Assert.IsTrue(result.Succeeded, templateId + ": " + result.ErrorMessage);
                    Assert.IsNotEmpty(result.Answer, templateId + " returned an empty answer.");
                    TestContext.Progress.WriteLine("XRAI_TEMPLATE_LIVE template=" + templateId + " answer=" + result.Answer);
                    if (graph.Nodes.Exists(node => node.NodeType == "rag"))
                    {
                        Assert.Greater(result.Citations.Count, 0, templateId + " did not return retrieved evidence.");
                        Assert.IsTrue(result.Citations.Exists(item => item.Content.IndexOf("blue gauge", StringComparison.OrdinalIgnoreCase) >= 0),
                            templateId + " did not return the source fact used by its question.");
                        Assert.IsTrue(result.Answer.IndexOf("blue", StringComparison.OrdinalIgnoreCase) >= 0 &&
                            result.Answer.IndexOf("gauge", StringComparison.OrdinalIgnoreCase) >= 0,
                            templateId + " did not include the retrieved critical fact. Answer: " + result.Answer);
                    }
                    if (sceneContext != null)
                    {
                        Assert.IsNotEmpty(result.CapturedContextSummary, templateId + " did not capture registered scene state.");
                        Assert.IsTrue(templateSceneObjects.Exists(id => result.CapturedContextSummary.Contains(id)), templateId);
                        if (templateId == "equipment_troubleshooting")
                            Assert.IsTrue(templateSceneObjects.TrueForAll(id => result.CapturedContextSummary.Contains(id)),
                                "Equipment guidance must include multiple reusable equipment instances.");
                    }
                    foreach (string objectId in templateSceneObjects) ContextManager.UnregisterObject(objectId);
                }
            }
            finally
            {
                XraiToolkitServices.KnowledgeProvider = previousKnowledge;
                foreach (string objectId in registeredSceneObjects) ContextManager.UnregisterObject(objectId);
                if (File.Exists(document)) File.Delete(document);
            }
        }

        [Test]
        public async Task ChatbotAndNpcTemplates_RetainPriorTurnAcrossLiveOllamaInference()
        {
            const string endpoint = "http://127.0.0.1:11434";
            try
            {
                using (var client = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(2) })
                    if (!client.GetStringAsync(endpoint + "/api/tags").GetAwaiter().GetResult().Contains("qwen3:4b"))
                        Assert.Ignore("Ollama qwen3:4b is not installed; credential-independent memory coverage remains available.");
            }
            catch (Exception) { Assert.Ignore("Local Ollama is unavailable; live memory-provider acceptance cannot run."); }

            foreach (string templateId in new[] { "ai_chatbot", "intelligent_npc" })
            {
                string session = "template-live-memory-" + templateId + "-" + Guid.NewGuid().ToString("N");
                WorkflowGraph graph = ApplicationTemplateRegistry.Build(templateId);
                WorkflowNode llm = graph.Nodes.Find(node => node.NodeType == "llm");
                llm.ProviderMode = "ollama";
                llm.Model = "qwen3:4b";
                llm.EndpointUrl = endpoint;
                llm.Streaming = false;
                llm.TimeoutSeconds = 90;
                llm.MaxTokens = 64;
                llm.ContextWindowTokens = 2048;
                WorkflowNode systemPrompt = graph.Nodes.Find(node => node.NodeType == "system_prompt");
                if (systemPrompt != null) systemPrompt.SystemPrompt += " Use conversation history to recall exact facts the user stated.";
                else llm.SystemPrompt += " Use conversation history to recall exact facts the user stated.";
                WorkflowNode memory = graph.Nodes.Find(node => node.NodeType == "memory");
                memory.SessionId = session;
                memory.MemoryEnabled = true;
                SessionMemoryStore.ClearSession(session);
                try
                {
                    WorkflowExecutionResult first = await WorkflowRunner.ExecuteAsync(graph, "My avatar name is River. Remember it.");
                    Assert.IsTrue(first.Succeeded, templateId + ": " + first.ErrorMessage);
                    WorkflowExecutionResult second = await WorkflowRunner.ExecuteAsync(graph, "What is my avatar name?");
                    Assert.IsTrue(second.Succeeded, templateId + ": " + second.ErrorMessage);
                    StringAssert.Contains("River", second.Answer, templateId + " did not use the prior live conversation turn.");
                }
                finally { SessionMemoryStore.ClearSession(session); }
            }
        }

        [Test]
        public async Task SceneVoiceKnowledgeTemplate_ExecutesSpeechRagSceneMemoryAndAudioWithLiveOllama()
        {
            const string endpoint = "http://127.0.0.1:11434";
            try
            {
                using (var client = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(2) })
                    if (!client.GetStringAsync(endpoint + "/api/tags").GetAwaiter().GetResult().Contains("qwen3:4b"))
                        Assert.Ignore("Ollama qwen3:4b is not installed; integrated speech acceptance needs the local model.");
            }
            catch (Exception) { Assert.Ignore("Local Ollama is unavailable; integrated speech acceptance cannot run."); }

            var portProbe = new TcpListener(IPAddress.Loopback, 0);
            portProbe.Start();
            int port = ((IPEndPoint)portProbe.LocalEndpoint).Port;
            portProbe.Stop();
            byte[] wav = XRAI.Toolkit.Runtime.Voice.WavUtility.EncodePcm16Wav(new[] { 0.1f, -0.1f, 0.2f, -0.2f }, 1, 16000);
            string document = Path.Combine(Path.GetTempPath(), "xrai-scene-voice-" + Guid.NewGuid().ToString("N") + ".txt");
            string session = "scene-voice-" + Guid.NewGuid().ToString("N");
            string sceneObjectId = "workbench-" + Guid.NewGuid().ToString("N");
            File.WriteAllText(document, "At the workbench, verify the blue pressure gauge reads zero before opening the valve panel.");
            Assert.IsTrue(ContextManager.RegisterObject(new SemanticObjectDescriptor { ObjectId = sceneObjectId, DisplayName = "Valve Workbench" }));

            using (var listener = new HttpListener())
            {
                listener.Prefixes.Add("http://127.0.0.1:" + port + "/");
                listener.Start();
                var stop = new CancellationTokenSource();
                Task server = Task.Run(async () =>
                {
                    while (!stop.IsCancellationRequested)
                    {
                        try
                        {
                            HttpListenerContext context = await listener.GetContextAsync();
                            if (context.Request.Url.AbsolutePath == "/stt")
                            {
                                byte[] json = Encoding.UTF8.GetBytes("{\"text\":\"What must I check before opening the valve panel?\"}");
                                context.Response.ContentType = "application/json";
                                await context.Response.OutputStream.WriteAsync(json, 0, json.Length);
                            }
                            else if (context.Request.Url.AbsolutePath == "/tts")
                            {
                                context.Response.ContentType = "audio/wav";
                                await context.Response.OutputStream.WriteAsync(wav, 0, wav.Length);
                            }
                            else context.Response.StatusCode = 404;
                            context.Response.Close();
                        }
                        catch { break; }
                    }
                });

                try
                {
                    WorkflowGraph graph = ApplicationTemplateRegistry.Build("scene_voice_knowledge_assistant");
                    WorkflowNode llm = graph.Nodes.Find(node => node.NodeType == "llm");
                    llm.ProviderMode = "ollama";
                    llm.Model = "qwen3:4b";
                    llm.EndpointUrl = endpoint;
                    llm.Streaming = false;
                    llm.TimeoutSeconds = 90;
                    llm.MaxTokens = 96;
                    llm.ContextWindowTokens = 2048;
                    WorkflowNode rag = graph.Nodes.Find(node => node.NodeType == "rag");
                    rag.DocumentPath = document;
                    rag.RetrievalMode = "lexical";
                    rag.KnowledgeBaseId = "kb-scene-voice-" + Guid.NewGuid().ToString("N");
                    WorkflowNode stt = graph.Nodes.Find(node => node.NodeType == "speech_to_text");
                    stt.SttEndpointUrl = "http://127.0.0.1:" + port + "/stt";
                    WorkflowNode tts = graph.Nodes.Find(node => node.NodeType == "text_to_speech");
                    tts.TtsEndpointUrl = "http://127.0.0.1:" + port + "/tts";
                    tts.TtsOptional = false;
                    WorkflowNode memory = graph.Nodes.Find(node => node.NodeType == "memory");
                    memory.SessionId = session;
                    memory.MemoryEnabled = true;
                    WorkflowNode scene = graph.Nodes.Find(node => node.NodeType == "scene_context");
                    scene.TargetObjectId = sceneObjectId;

                    WorkflowExecutionResult result = await WorkflowRunner.ExecuteAsync(graph, audioOverrideWav: wav);
                    Assert.IsTrue(result.Succeeded, result.ErrorMessage);
                    Assert.AreEqual("What must I check before opening the valve panel?", result.SubmittedQuestion);
                    Assert.IsNotEmpty(result.Answer);
                    TestContext.Progress.WriteLine("XRAI_SCENE_VOICE_LIVE answer=" + result.Answer);
                    Assert.IsTrue(result.Answer.IndexOf("blue", StringComparison.OrdinalIgnoreCase) >= 0 &&
                        result.Answer.IndexOf("zero", StringComparison.OrdinalIgnoreCase) >= 0,
                        "The live answer must state the critical blue gauge/zero fact. Answer: " + result.Answer);
                    Assert.Greater(result.Citations.Count, 0);
                    Assert.IsTrue(result.Citations.Exists(item => item.Content.IndexOf("blue pressure gauge", StringComparison.OrdinalIgnoreCase) >= 0));
                    StringAssert.Contains(sceneObjectId, result.CapturedContextSummary);
                    Assert.IsNotEmpty(result.MemorySummary);
                    Assert.IsNotEmpty(result.SynthesizedAudioWav);
                    Assert.IsTrue(result.Traces.Exists(trace => trace.NodeTitle == "Speech to Text" && trace.Status == "Succeeded"));
                    Assert.IsTrue(result.Traces.Exists(trace => trace.NodeTitle == "Knowledge Retrieval" && trace.Status == "Succeeded"));
                    Assert.IsTrue(result.Traces.Exists(trace => trace.NodeTitle == "Text to Speech" && trace.Status == "Succeeded"));
                }
                finally
                {
                    SessionMemoryStore.ClearSession(session);
                    ContextManager.UnregisterObject(sceneObjectId);
                    stop.Cancel();
                    listener.Stop();
                    try { await server; } catch { }
                    if (File.Exists(document)) File.Delete(document);
                }
            }
        }

        [Test]
        public async Task IndustrialAndEventTemplates_ExecuteStructuredActionWithRequestBoundApproval()
        {
            string endpoint = "http://127.0.0.1:11434";
            try
            {
                using (var client = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(2) })
                    if (!client.GetStringAsync(endpoint + "/api/tags").GetAwaiter().GetResult().Contains("qwen3:4b")) Assert.Ignore("Ollama qwen3:4b is not installed.");
            }
            catch (Exception) { Assert.Ignore("Local Ollama is unavailable; live action template acceptance cannot run."); }

            var previousDispatcher = WorkflowRunner.Dispatcher;
            var previousApproval = WorkflowRunner.ActionApprovalHandler;
            var previousActions = XraiToolkitServices.ActionRegistry;
            var previousProfile = XraiToolkitServices.ActiveEvaluationProfile;
            var dispatcher = new WorkflowRuntimeServiceDispatcher();
            var actions = new AiActionRegistry();
            int actionCalls = 0;
            int approvalCalls = 0;
            actions.Register(new AiActionDefinition
            {
                ActionId = "safe_inspection",
                TargetObjectId = "valve_01",
                RequiresConfirmation = true,
                Parameters = { new AiActionParameterSchema { Name = "approved", ParameterType = "boolean" } },
                Handler = _ => actionCalls++
            });
            WorkflowRunner.Dispatcher = dispatcher;
            XraiToolkitServices.ActionRegistry = actions;
            WorkflowRunner.ActionApprovalHandler = (requestId, proposal, token) =>
            {
                approvalCalls++;
                return Task.FromResult(dispatcher.AuthorizationService.IssueApproval(requestId, proposal.ActionId,
                    proposal.TargetObjectId, proposal.Parameters).TokenId);
            };

            string document = Path.Combine(Path.GetTempPath(), "xrai-approval-template-" + Guid.NewGuid().ToString("N") + ".txt");
            File.WriteAllText(document, "Before opening valve_01, isolate pressure and check the blue gauge.");
            try
            {
                foreach (string templateId in new[] { "industrial_training", "event_driven_automation" })
                {
                    WorkflowGraph graph = ApplicationTemplateRegistry.Build(templateId);
                    WorkflowNode llm = graph.Nodes.Find(node => node.NodeType == "llm");
                    llm.ProviderMode = "ollama";
                    llm.Model = "qwen3:4b";
                    llm.EndpointUrl = endpoint;
                    llm.Streaming = false;
                    llm.TimeoutSeconds = 60f;
                    llm.MaxTokens = 128;
                    llm.ContextWindowTokens = 2048;
                    llm.StructuredJsonOutput = true;
                    llm.SystemPrompt = "Return only a JSON object with string fields answer, requested_action, target_object_id and an object field parameters. Use requested_action safe_inspection, target_object_id valve_01, parameters {approved:true}. The answer must say to check the blue gauge before opening the panel.";
                    WorkflowNode promptNode = graph.Nodes.Find(node => node.NodeType == "system_prompt");
                    if (promptNode != null) promptNode.SystemPrompt = llm.SystemPrompt;
                    graph.Nodes.Find(node => node.NodeType == "approved_action").ApprovedActionId = "safe_inspection";
                    WorkflowNode rag = graph.Nodes.Find(node => node.NodeType == "rag");
                    if (rag != null) { rag.DocumentPath = document; rag.RetrievalMode = "lexical"; }

                    WorkflowExecutionResult result = await WorkflowRunner.ExecuteAsync(graph,
                        "Check the blue gauge before opening valve_01.");
                    Assert.IsTrue(result.Succeeded, templateId + ": " + result.ErrorMessage + " Raw=" + result.Answer);
                    Assert.IsNotNull(result.StructuredPayload, templateId + " did not validate its JSON response.");
                    Assert.AreEqual("safe_inspection", result.StructuredPayload.RequestedAction, templateId);
                    Assert.IsTrue(result.Traces.Exists(trace => trace.NodeTitle == "Human Confirmation" && trace.Status == "Succeeded"), templateId);
                    Assert.IsTrue(result.Traces.Exists(trace => trace.NodeTitle == "Approved Action" && trace.Status == "Succeeded"), templateId);
                }
                Assert.AreEqual(2, approvalCalls);
                Assert.AreEqual(2, actionCalls);
            }
            finally
            {
                WorkflowRunner.Dispatcher = previousDispatcher;
                WorkflowRunner.ActionApprovalHandler = previousApproval;
                XraiToolkitServices.ActionRegistry = previousActions;
                XraiToolkitServices.ActiveEvaluationProfile = previousProfile;
                if (File.Exists(document)) File.Delete(document);
            }
        }
    }
}
