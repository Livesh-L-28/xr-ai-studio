using System.Collections;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using XRAI.Toolkit.Runtime.Configuration;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Extensibility;
using XRAI.Toolkit.Runtime.Vision;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using XRAI.Toolkit.Components;
using XRAI.Toolkit.Runtime.Workflow;

namespace XRAI.Toolkit.Core.Tests.PlayMode
{
    /// <summary>Verifies the package-to-scene path developers use: saved workflow, attached runner, Play execution.</summary>
    public sealed class PackagedWorkflowScenePlayModeTests
    {
        private sealed class VisionContextProvider : IAiAssistantProvider
        {
            public string ProviderName => "scene_vision_context_test";
            public string Observation;
            public Task<AiQueryResponse> QueryAsync(AiQueryRequest request, CancellationToken cancellationToken)
            {
                if (request.Context?.Properties != null)
                    request.Context.Properties.TryGetValue("vision_observation", out Observation);
                return Task.FromResult(new AiQueryResponse
                {
                    Status = AiRequestStatus.Succeeded,
                    Answer = Observation != null && Observation.IndexOf("green valve", System.StringComparison.OrdinalIgnoreCase) >= 0
                        ? "Scene camera detected a green valve." : "No grounded valve color was supplied."
                });
            }
        }

        [UnityTest]
        public IEnumerator VisionTemplate_CapturesSceneCamera_AndGroundsAnswerFromProviderResult()
        {
            var portProbe = new TcpListener(IPAddress.Loopback, 0);
            portProbe.Start();
            int port = ((IPEndPoint)portProbe.LocalEndpoint).Port;
            portProbe.Stop();
            string requestBody = null;
            using (var listener = new HttpListener())
            {
                listener.Prefixes.Add("http://127.0.0.1:" + port + "/");
                listener.Start();
                Task server = Task.Run(async () =>
                {
                    try
                    {
                        var context = await listener.GetContextAsync();
                        using (var reader = new StreamReader(context.Request.InputStream, context.Request.ContentEncoding))
                            requestBody = await reader.ReadToEndAsync();
                        byte[] payload = Encoding.UTF8.GetBytes("{\"Succeeded\":true,\"SummaryText\":\"The captured frame shows a green valve_01.\"}");
                        context.Response.ContentType = "application/json";
                        await context.Response.OutputStream.WriteAsync(payload, 0, payload.Length);
                        context.Response.Close();
                    }
                    catch { }
                });

                GameObject sceneObject = new GameObject("Vision Assistant Scene Workflow");
                Camera camera = sceneObject.AddComponent<Camera>();
                camera.enabled = true;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.green;
                WorkflowAsset asset = ScriptableObject.CreateInstance<WorkflowAsset>();
                XraiVisionManagerProfileAsset profile = ScriptableObject.CreateInstance<XraiVisionManagerProfileAsset>();
                profile.providerId = "scene-http-vision";
                profile.endpointUrl = "http://127.0.0.1:" + port + "/vision";
                profile.task = VisionTaskKind.VisionLanguage;
                profile.timeoutSeconds = 5;
                string providerId = "scene-vision-answer-" + System.Guid.NewGuid().ToString("N");
                var llm = new VisionContextProvider();
                XraiProviderRegistry.RegisterLlmProvider(providerId, _ => llm);
                WorkflowGraph graph = XRAI.Toolkit.Runtime.Templates.ApplicationTemplateRegistry.Build("vision_assistant");
                graph.Nodes.Find(node => node.NodeType == "llm").ProviderMode = providerId;
                graph.Nodes.Find(node => node.NodeType == "vision_input").VisionTask = "VisionLanguage";
                asset.SaveGraph(graph);
                RuntimeWorkflowRunner runner = sceneObject.AddComponent<RuntimeWorkflowRunner>();
                runner.SetWorkflowAsset(asset);
                runner.SetVisionConfiguration(camera, profile);

                var run = runner.RunAsync("What color is the valve in this scene?");
                float deadline = Time.realtimeSinceStartup + 15f;
                while (!run.IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.IsTrue(run.IsCompleted, "Camera capture and local vision endpoint exceeded the PlayMode deadline.");
                Assert.IsTrue(run.Result.Succeeded, run.Result.ErrorMessage);
                Assert.AreEqual("Scene camera detected a green valve.", run.Result.Answer);
                Assert.IsNotNull(requestBody);
                StringAssert.Contains("image_base64", requestBody);
                StringAssert.Contains("What color is the valve in this scene?", requestBody);
                StringAssert.Contains("green valve", llm.Observation);
                Assert.IsTrue(run.Result.Traces.Exists(trace => trace.NodeTitle == "Vision Input" && trace.Status == "Succeeded"));

                listener.Stop();
                while (!server.IsCompleted) yield return null;
                Object.Destroy(sceneObject);
                Object.Destroy(asset);
                Object.Destroy(profile);
            }
        }

        [UnityTest]
        public IEnumerator InstalledPackage_ConfiguredOllamaWorkflow_AttachedToScene_RunsLiveInPlayMode()
        {
            string models;
            using (var client = new HttpClient { Timeout = System.TimeSpan.FromSeconds(5) })
            {
                var check = client.GetStringAsync("http://127.0.0.1:11434/api/tags");
                while (!check.IsCompleted) yield return null;
                Assert.IsFalse(check.IsFaulted, "The configured local Ollama service must be reachable for this live-provider acceptance.");
                models = check.Result;
            }
            StringAssert.Contains("qwen3:4b", models, "Install qwen3:4b before running the live scene acceptance.");

            var graph = new WorkflowGraph { WorkflowName = "Live Ollama Scene Acceptance" };
            var input = new WorkflowNode { NodeType = "text_input", Title = "Question", SampleInputText = "Say hello to an XR developer in one concise sentence." };
            var llm = new WorkflowNode { NodeType = "llm", Title = "Configured Ollama", ProviderMode = "ollama", Model = "qwen3:4b",
                EndpointUrl = "http://127.0.0.1:11434", TimeoutSeconds = 120, MaxTokens = 96, Temperature = 0.1f, Streaming = false };
            var output = new WorkflowNode { NodeType = "chat_output", Title = "Answer" };
            graph.Nodes.AddRange(new[] { input, llm, output });
            graph.Edges.Add(new WorkflowEdge { FromNodeId = input.NodeId, FromPortId = "text_out", ToNodeId = llm.NodeId, ToPortId = "query_in" });
            graph.Edges.Add(new WorkflowEdge { FromNodeId = llm.NodeId, FromPortId = "text_out", ToNodeId = output.NodeId, ToPortId = "text_in" });

            WorkflowAsset asset = ScriptableObject.CreateInstance<WorkflowAsset>();
            asset.SaveGraph(graph);
            GameObject sceneObject = new GameObject("Live Ollama Scene Workflow");
            RuntimeWorkflowRunner runner = sceneObject.AddComponent<RuntimeWorkflowRunner>();
            runner.SetWorkflowAsset(asset);
            var run = runner.RunAsync("Say hello to an XR developer in one concise sentence.");
            float deadline = Time.realtimeSinceStartup + 130f;
            while (!run.IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;
            if (!run.IsCompleted) runner.Stop();
            Assert.IsTrue(run.IsCompleted, "Live workflow exceeded the explicit 130-second PlayMode budget.");
            Assert.IsTrue(run.Result.Succeeded, run.Result.ErrorMessage);
            Assert.AreEqual("ollama", run.Result.ProviderMode);
            Assert.AreEqual("qwen3:4b", run.Result.Model);
            Assert.IsNotEmpty(run.Result.Answer);
            Assert.IsNotNull(run.Result.ModelLoadDurationMs);
            Assert.IsNotNull(run.Result.GenerationDurationMs);
            Object.Destroy(sceneObject);
            Object.Destroy(asset);
            yield return null;
        }

        [UnityTest]
        public IEnumerator SavedWorkflowAsset_AttachedToSceneObject_RunsThroughPlayComponent()
        {
            var graph = new WorkflowGraph { WorkflowName = "Scene Play Acceptance" };
            var input = new WorkflowNode { NodeType = "text_input", Title = "Question", SampleInputText = "Explain the scene workflow." };
            var llm = new WorkflowNode { NodeType = "llm", Title = "Mock Provider", ProviderMode = "mock", Model = "mock" };
            var output = new WorkflowNode { NodeType = "chat_output", Title = "Answer" };
            graph.Nodes.AddRange(new[] { input, llm, output });
            graph.Edges.Add(new WorkflowEdge { FromNodeId = input.NodeId, FromPortId = "text_out", ToNodeId = llm.NodeId, ToPortId = "query_in" });
            graph.Edges.Add(new WorkflowEdge { FromNodeId = llm.NodeId, FromPortId = "text_out", ToNodeId = output.NodeId, ToPortId = "text_in" });

            WorkflowAsset asset = ScriptableObject.CreateInstance<WorkflowAsset>();
            asset.name = "Scene Play Acceptance Workflow";
            asset.SaveGraph(graph);
            GameObject sceneObject = new GameObject("XR AI Workflow Runner Attachment");
            RuntimeWorkflowRunner runner = sceneObject.AddComponent<RuntimeWorkflowRunner>();
            runner.SetWorkflowAsset(asset);
            string eventAnswer = null;
            runner.OnAnswer.AddListener(value => eventAnswer = value);
            yield return null;

            var run = runner.RunAsync("Run from an existing scene in Play mode.");
            while (!run.IsCompleted) yield return null;
            Assert.IsTrue(run.Result.Succeeded, run.Result.ErrorMessage);
            Assert.IsNotEmpty(run.Result.Answer);
            Assert.AreEqual(run.Result.Answer, eventAnswer, "The attached component must dispatch its actual answer event.");
            Assert.AreSame(run.Result, runner.LastResult);
            Assert.IsFalse(runner.IsRunning);

            Object.Destroy(sceneObject);
            Object.Destroy(asset);
            yield return null;
        }
    }
}
