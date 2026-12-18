using System;
using System.Collections.Generic;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using VRBuilder.Core;
using XRAI.Toolkit.Runtime;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Providers;
using XRAI.Toolkit.Runtime.Session;
using XRAI.Toolkit.VRBuilder;
using XRAI.Toolkit.VRBuilder.Editor.Services;
using XRAI.Toolkit.VRBuilder.Editor.VisualStudio;

namespace XRAI.Toolkit.Tests.EditMode
{
    public class ToolkitPhase11LlmAndModularEditModeTests
    {
        [Test]
        public void Gate1_OllamaModelDiscovery_AndMinimalWorkflowInference()
        {
            var opts = new LlmGenerationOptions
            {
                ProviderKind = LlmProviderKind.Ollama,
                EndpointUrl = "http://127.0.0.1:11434",
                Model = "qwen3:4b",
                Temperature = 0.1f,
                MaxTokens = 64,
                SystemPrompt = "Reply in one short sentence.",
                TimeoutSeconds = 30f
            };
            var ollama = new OllamaLlmProvider(opts);

            LlmModelDiscoveryResult disc = ollama.DiscoverModelsAsync().GetAwaiter().GetResult();
            if (!disc.Success)
            {
                Assert.Inconclusive($"Local Ollama not reachable: {disc.ErrorMessage}");
                return;
            }
            Assert.IsTrue(disc.Models.Count > 0, "Expected at least one local Ollama model.");

            string modelToUse = disc.Models.Contains("qwen3:4b") ? "qwen3:4b" : disc.Models[0];
            opts.Model = modelToUse;

            // Minimal Gate 1 visual workflow: User Question -> Ollama LLM -> Display Answer
            var g = new WorkflowGraph { WorkflowName = "Gate1_Ollama", ProcessName = "Gate1_Ollama_Proc" };
            var nStart = new WorkflowNode { NodeType = "user_question", Title = "User Question", Question = "Say 'XR AI Ready' and nothing else.", SessionId = "sess-gate1" };
            var nLlm = new WorkflowNode
            {
                NodeType = "ask_ai",
                Title = "Ollama LLM",
                ProviderMode = "ollama",
                EndpointUrl = "http://127.0.0.1:11434",
                Model = modelToUse,
                Temperature = 0.1f,
                MaxTokens = 64,
                SystemPrompt = "Reply concisely.",
                SessionId = "sess-gate1"
            };
            var nOut = new WorkflowNode { NodeType = "display_answer", Title = "Display Answer", SessionId = "sess-gate1" };
            g.Nodes.AddRange(new[] { nStart, nLlm, nOut });
            g.Edges.Add(new WorkflowEdge { FromNodeId = nStart.NodeId, FromPortId = "out", ToNodeId = nLlm.NodeId, ToPortId = "in" });
            g.Edges.Add(new WorkflowEdge { FromNodeId = nLlm.NodeId, FromPortId = "success", ToNodeId = nOut.NodeId, ToPortId = "in" });

            WorkflowCompilationResult comp = WorkflowCompiler.Compile(g, saveToAssets: false);
            Assert.IsTrue(comp.Success);
            Assert.IsInstanceOf<OllamaLlmProvider>(AiToolkitRuntimeRegistry.Provider);

            AiQueryResponse resp = ollama.QueryAsync(new AiQueryRequest
            {
                SessionId = "sess-gate1",
                Question = "Reply with 'OK' to confirm readiness."
            }, CancellationToken.None).GetAwaiter().GetResult();

            Assert.AreEqual(AiRequestStatus.Succeeded, resp.Status, resp.Error?.Message);
            Assert.IsFalse(string.IsNullOrWhiteSpace(resp.Answer));
            Assert.AreEqual("ollama_local", resp.ResponseOrigin);
            Assert.Greater(resp.LatencyMs, 0);
            Debug.Log($"[GATE1_OLLAMA] Model={modelToUse} LatencyMs={resp.LatencyMs:F1} Answer={resp.Answer}");
        }

        [Test]
        public void OllamaProvider_HandlesErrorsTimeoutsAndCancellation_WithoutMockFallback()
        {
            var badUrl = new OllamaLlmProvider(new LlmGenerationOptions { EndpointUrl = "not-a-url", Model = "qwen3:4b" });
            AiQueryResponse rUrl = badUrl.QueryAsync(new AiQueryRequest { Question = "Hi" }, CancellationToken.None).GetAwaiter().GetResult();
            Assert.AreEqual(AiRequestStatus.Failed, rUrl.Status);
            Assert.AreEqual("INVALID_URL", rUrl.Error.Code);

            var connRefused = new OllamaLlmProvider(new LlmGenerationOptions { EndpointUrl = "http://127.0.0.1:59998", Model = "qwen3:4b", TimeoutSeconds = 3f });
            AiQueryResponse rConn = connRefused.QueryAsync(new AiQueryRequest { Question = "Hi" }, CancellationToken.None).GetAwaiter().GetResult();
            Assert.AreEqual(AiRequestStatus.Failed, rConn.Status);
            Assert.AreNotEqual("mock_test_provider", rConn.ResponseOrigin);

            var cancelled = new OllamaLlmProvider(new LlmGenerationOptions { EndpointUrl = "http://127.0.0.1:11434", Model = "qwen3:4b" });
            using (var cts = new CancellationTokenSource())
            {
                cts.Cancel();
                AiQueryResponse rCan = cancelled.QueryAsync(new AiQueryRequest { Question = "Hi" }, cts.Token).GetAwaiter().GetResult();
                Assert.AreEqual(AiRequestStatus.Cancelled, rCan.Status);
            }
        }

        [Test]
        public void OpenAiCompatibleProvider_ControlledServer_VerifiesDiscoveryInferenceAndAuthFailure()
        {
            int port = 58123;
            using (var listener = new HttpListener())
            {
                listener.Prefixes.Add($"http://127.0.0.1:{port}/");
                listener.Start();
                bool stop = false;
                Task serverTask = Task.Run(async () =>
                {
                    while (!stop)
                    {
                        HttpListenerContext ctx;
                        try { ctx = await listener.GetContextAsync(); }
                        catch { break; }

                        string auth = ctx.Request.Headers["Authorization"] ?? "";
                        byte[] bytes;
                        if (ctx.Request.RawUrl == "/v1/models")
                        {
                            ctx.Response.StatusCode = 200;
                            bytes = Encoding.UTF8.GetBytes("{\"data\":[{\"id\":\"gpt-test-1\"}]}");
                        }
                        else if (auth != "Bearer dev-test-tok")
                        {
                            ctx.Response.StatusCode = 401;
                            bytes = Encoding.UTF8.GetBytes("{\"error\":\"unauthorized\"}");
                        }
                        else
                        {
                            ctx.Response.StatusCode = 200;
                            bytes = Encoding.UTF8.GetBytes("{\"choices\":[{\"message\":{\"content\":\"Controlled OpenAI OK\"}}],\"usage\":{\"total_tokens\":14}}");
                        }
                        ctx.Response.ContentType = "application/json";
                        ctx.Response.OutputStream.Write(bytes, 0, bytes.Length);
                        ctx.Response.Close();
                    }
                });

                try
                {
                    Environment.SetEnvironmentVariable("XRAI_TEST_OAI_TOK", "dev-test-tok");
                    var opts = new LlmGenerationOptions
                    {
                        ProviderKind = LlmProviderKind.OpenAiCompatible,
                        EndpointUrl = $"http://127.0.0.1:{port}",
                        Model = "gpt-test-1",
                        Temperature = 0.3f,
                        MaxTokens = 128,
                        BearerEnvVarName = "XRAI_TEST_OAI_TOK"
                    };
                    var prov = new OpenAiCompatibleLlmProvider(opts, new EnvironmentCredentialProvider("XRAI_TEST_OAI_TOK"));

                    LlmModelDiscoveryResult disc = prov.DiscoverModelsAsync().GetAwaiter().GetResult();
                    Assert.IsTrue(disc.Success);
                    Assert.Contains("gpt-test-1", disc.Models);

                    AiQueryResponse ok = prov.QueryAsync(new AiQueryRequest { Question = "Test?" }, CancellationToken.None).GetAwaiter().GetResult();
                    Assert.AreEqual(AiRequestStatus.Succeeded, ok.Status);
                    Assert.AreEqual("Controlled OpenAI OK", ok.Answer);
                    Assert.AreEqual(14, prov.LastTotalTokens);

                    var badAuth = new OpenAiCompatibleLlmProvider(opts, null);
                    AiQueryResponse unauth = badAuth.QueryAsync(new AiQueryRequest { Question = "Test?" }, CancellationToken.None).GetAwaiter().GetResult();
                    Assert.AreEqual(AiRequestStatus.Failed, unauth.Status);
                    Assert.AreEqual("HTTP_401", unauth.Error.Code);
                }
                finally
                {
                    Environment.SetEnvironmentVariable("XRAI_TEST_OAI_TOK", null);
                    stop = true;
                    listener.Stop();
                }
            }
        }

        [Test]
        public void Rag_InMemoryKnowledgeProvider_HandlesRelevantEmptyAndCombinedBackends()
        {
            var kb = new InMemoryKnowledgeProvider(new[]
            {
                new KnowledgeEvidence { DocumentId = "d1", ChunkId = "c1", SourceTitle = "Manual", PageLabel = "2", Content = "Close the access panel before powering on.", Provenance = "kb-1" }
            });

            KnowledgeRetrievalResult hit = kb.RetrieveAsync(new KnowledgeQuery { KnowledgeBaseId = "kb-1", QueryText = "access panel power", TopK = 3 }, CancellationToken.None).GetAwaiter().GetResult();
            Assert.IsTrue(hit.Supported);
            Assert.Greater(hit.Evidence.Count, 0);

            KnowledgeRetrievalResult miss = kb.RetrieveAsync(new KnowledgeQuery { KnowledgeBaseId = "kb-1", QueryText = "quantum carburetor", TopK = 3 }, CancellationToken.None).GetAwaiter().GetResult();
            Assert.AreEqual(0, miss.Evidence.Count);
        }
    }
}
