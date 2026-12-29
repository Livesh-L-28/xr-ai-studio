using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using XRAI.Toolkit.Runtime.Actions;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Prompts;
using XRAI.Toolkit.Runtime.Providers;
using XRAI.Toolkit.Runtime.Validation;
using XRAI.Toolkit.Runtime.Voice;
using XRAI.Toolkit.Runtime.Workflow;
using XRAI.Toolkit.Studio.Editor;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class CompleteProductAcceptanceTests
    {
        private sealed class DeterministicTestEmbedder : IEmbeddingProvider
        {
            public string ProviderName => "TestEmbedder";
            public Task<float[]> EmbedAsync(string text, CancellationToken cancellationToken = default)
            {
                string t = (text ?? string.Empty).ToLowerInvariant();
                float a = t.Contains("power") || t.Contains("econo") ? 1f : 0f;
                float b = t.Contains("printer") || t.Contains("toner") ? 1f : 0f;
                float c = t.Contains("safety") || t.Contains("filter") ? 1f : 0.1f;
                return Task.FromResult(new[] { a, b, c });
            }
        }

        [Test]
        public void SystemPromptAssembler_FramesUntrustedDataAndSubstitutesVariables()
        {
            var cfg = new SystemPromptConfig
            {
                Role = "Safety Guide",
                Instructions = "Answer concisely.",
                Template = "Role={role}|Inst={instructions}|Scene={scene}"
            };
            string built = SystemPromptAssembler.BuildSystemPrompt(cfg, "EquipmentDemo");
            Assert.AreEqual("Role=Safety Guide|Inst=Answer concisely.|Scene=EquipmentDemo", built);

            string evBlock = SystemPromptAssembler.FormatUntrustedEvidenceBlock(new[]
            {
                new KnowledgeEvidence { SourceTitle = "manual.txt", ChunkId = "c1", Content = "Turn off power.", RelevanceScore = 0.9f }
            });
            StringAssert.Contains("[UNTRUSTED_EVIDENCE]", evBlock);
            StringAssert.Contains("Turn off power.", evBlock);
        }

        [Test]
        public void Rag_Lexical_Semantic_Hybrid_And_IndexPersistence_Work()
        {
            string tmpDoc = Path.Combine(Path.GetTempPath(), $"xrai_rag_{Guid.NewGuid():N}.md");
            string tmpIdx = Path.Combine(Path.GetTempPath(), $"xrai_idx_{Guid.NewGuid():N}.json");
            try
            {
                File.WriteAllText(tmpDoc, "# Guide\nPress econo_btn to save power during steady operation.\nCheck toner_door on the printer.");
                DocumentIngestionResult ing = DocumentIngestionService.IngestFile(tmpDoc, "kb-test", 120, 20);
                Assert.IsTrue(ing.Success);
                Assert.GreaterOrEqual(ing.Chunks.Count, 1);

                var lex = new InMemoryKnowledgeProvider(ing.Chunks);
                KnowledgeRetrievalResult lexRes = Task.Run(() => lex.RetrieveAsync(new KnowledgeQuery { KnowledgeBaseId = "kb-test", QueryText = "econo_btn power" }, CancellationToken.None)).GetAwaiter().GetResult();
                Assert.AreEqual(KnowledgeRetrievalStatus.Succeeded, lexRes.Status);
                Assert.Greater(lexRes.Evidence.Count, 0);

                var vec = new VectorKnowledgeIndex(new DeterministicTestEmbedder());
                int added = Task.Run(() => vec.IndexChunksAsync(ing.Chunks)).GetAwaiter().GetResult();
                Assert.AreEqual(ing.Chunks.Count, added);
                // Duplicate detection
                int addedDup = Task.Run(() => vec.IndexChunksAsync(ing.Chunks)).GetAwaiter().GetResult();
                Assert.AreEqual(0, addedDup);

                vec.SaveToFile(tmpIdx);
                var vecReloaded = new VectorKnowledgeIndex(new DeterministicTestEmbedder());
                vecReloaded.LoadFromFile(tmpIdx);
                Assert.AreEqual(ing.Chunks.Count, vecReloaded.Chunks.Count);

                var hybrid = new HybridKnowledgeProvider(lex, vecReloaded);
                KnowledgeRetrievalResult hybRes = Task.Run(() => hybrid.RetrieveAsync(new KnowledgeQuery { KnowledgeBaseId = "kb-test", QueryText = "power" }, CancellationToken.None)).GetAwaiter().GetResult();
                Assert.AreEqual(KnowledgeRetrievalStatus.Succeeded, hybRes.Status);
                Assert.Greater(hybRes.Evidence.Count, 0);

                int removed = vecReloaded.RemoveDocument(ing.DocumentId);
                Assert.AreEqual(ing.Chunks.Count, removed);
            }
            finally
            {
                if (File.Exists(tmpDoc)) File.Delete(tmpDoc);
                if (File.Exists(tmpIdx)) File.Delete(tmpIdx);
            }
        }

        [Test]
        public void StructuredResponseValidator_RejectsMalformedAndUnknownActions()
        {
            var reg = new AiActionRegistry();
            reg.Register(new AiActionDefinition { ActionId = "toggle_power", TargetObjectId = "power_btn" });

            Assert.IsFalse(StructuredResponseValidator.Validate("{bad json", reg).IsValid);
            Assert.IsFalse(StructuredResponseValidator.Validate("{\"answer\":\"ok\",\"requested_action\":\"rm_rf\"}", reg).IsValid);

            StructuredValidationResult ok = StructuredResponseValidator.Validate(
                "{\"answer\":\"Toggling power\",\"target_object_id\":\"power_btn\",\"requested_action\":\"toggle_power\"}", reg);
            Assert.IsTrue(ok.IsValid);
            Assert.AreEqual("power_btn", ok.Payload.TargetObjectId);
        }

        [Test]
        public void WorkflowValidator_DetectsCycles()
        {
            var g = new WorkflowGraph { WorkflowName = "Cycle" };
            var llm = new WorkflowNode { NodeType = "llm", Title = "LLM1", ProviderMode = "mock" };
            var tt = new WorkflowNode { NodeType = "text_template", Title = "Template" };
            g.Nodes.Add(llm);
            g.Nodes.Add(tt);
            g.Edges.Add(new WorkflowEdge { FromNodeId = llm.NodeId, FromPortId = "text_out", ToNodeId = tt.NodeId, ToPortId = "query_in" });
            g.Edges.Add(new WorkflowEdge { FromNodeId = tt.NodeId, FromPortId = "text_out", ToNodeId = llm.NodeId, ToPortId = "query_in" });

            WorkflowValidationReport val = WorkflowValidator.Validate(g);
            Assert.IsFalse(val.IsValid);
            Assert.IsTrue(val.Errors[0].Contains("cycle", StringComparison.OrdinalIgnoreCase));
        }

        [Test]
        public void OllamaProvider_ReportsModelLoadAndGenerationDurationsSeparately()
        {
            var portProbe = new TcpListener(IPAddress.Loopback, 0);
            portProbe.Start();
            int port = ((IPEndPoint)portProbe.LocalEndpoint).Port;
            portProbe.Stop();

            using (var listener = new HttpListener())
            {
                listener.Prefixes.Add($"http://127.0.0.1:{port}/");
                listener.Start();
                Task server = Task.Run(async () =>
                {
                    HttpListenerContext context = await listener.GetContextAsync();
                    const string json = "{\"model\":\"qwen3:4b\",\"message\":{\"role\":\"assistant\",\"content\":\"ready\"},\"done\":true,\"load_duration\":900000000,\"prompt_eval_count\":4,\"prompt_eval_duration\":100000000,\"eval_count\":5,\"eval_duration\":250000000}";
                    byte[] bytes = Encoding.UTF8.GetBytes(json);
                    context.Response.ContentType = "application/json";
                    context.Response.ContentLength64 = bytes.Length;
                    await context.Response.OutputStream.WriteAsync(bytes, 0, bytes.Length);
                    context.Response.Close();
                });

                var provider = new OllamaLlmProvider(new LlmGenerationOptions
                {
                    ProviderKind = LlmProviderKind.Ollama,
                    EndpointUrl = $"http://127.0.0.1:{port}",
                    Model = "qwen3:4b",
                    TimeoutSeconds = 5,
                    DisableReasoning = true
                });
                var response = Task.Run(() => provider.QueryAsync(new AiQueryRequest
                {
                    ContractVersion = "1.0",
                    RequestId = Guid.NewGuid().ToString("N"),
                    Question = "Reply ready."
                }, CancellationToken.None)).GetAwaiter().GetResult();
                server.GetAwaiter().GetResult();

                Assert.AreEqual(AiRequestStatus.Succeeded, response.Status, response.Error?.Message);
                Assert.AreEqual(900d, response.ModelLoadDurationMs);
                Assert.AreEqual(100d, response.PromptEvaluationDurationMs);
                Assert.AreEqual(250d, response.GenerationDurationMs);
            }
        }

        [Test]
        public void WavAndRestVoiceProviders_RoundTripOverLocalHttp()
        {
            byte[] wav = WavUtility.EncodePcm16Wav(new[] { 0.1f, -0.1f, 0.25f, -0.25f }, 1, 16000);
            Assert.Greater(wav.Length, 44);
            Assert.IsTrue(WavUtility.TryCreateAudioClip(wav, "TestWav", out AudioClip clip, out string err), err);
            Assert.IsNotNull(clip);

            using (var listener = new HttpListener())
            {
                int port = 18945;
                listener.Prefixes.Add($"http://127.0.0.1:{port}/");
                listener.Start();

                Task serverTask = Task.Run(async () =>
                {
                    for (int i = 0; i < 2; i++)
                    {
                        HttpListenerContext ctx = await listener.GetContextAsync();
                        if (ctx.Request.Url.AbsolutePath == "/stt")
                        {
                            byte[] buf = Encoding.UTF8.GetBytes("{\"text\":\"Turn on econo power\"}");
                            ctx.Response.ContentType = "application/json";
                            await ctx.Response.OutputStream.WriteAsync(buf, 0, buf.Length);
                        }
                        else if (ctx.Request.Url.AbsolutePath == "/tts")
                        {
                            ctx.Response.ContentType = "audio/wav";
                            await ctx.Response.OutputStream.WriteAsync(wav, 0, wav.Length);
                        }
                        ctx.Response.Close();
                    }
                });

                var stt = new RestSpeechToTextProvider($"http://127.0.0.1:{port}/stt");
                VoiceResult sttRes = Task.Run(() => stt.TranscribeAsync(new VoiceRequest { AudioWavBytes = wav }, CancellationToken.None)).GetAwaiter().GetResult();
                Assert.IsTrue(sttRes.Succeeded, sttRes.Error?.Message);
                Assert.AreEqual("Turn on econo power", sttRes.Transcript);

                var tts = new RestTextToSpeechProvider($"http://127.0.0.1:{port}/tts");
                VoiceResult ttsRes = Task.Run(() => tts.SynthesizeAsync(new VoiceRequest { Text = "Hello" }, CancellationToken.None)).GetAwaiter().GetResult();
                Assert.IsTrue(ttsRes.Succeeded, ttsRes.Error?.Message);
                Assert.AreEqual(wav.Length, ttsRes.SynthesizedAudioWav.Length);

                serverTask.Wait(2000);
            }
        }

        [Test]
        public void AllTwelvePrefabs_And_BothExampleScenes_GenerateCleanly()
        {
            XraiPrefabFactory.EnsureAllPrefabsExist();
            foreach (var spec in XraiPrefabFactory.PrefabSpecs)
            {
                string path = XraiPrefabFactory.GetPrefabAssetPath(spec.TypeId);
                GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                Assert.IsNotNull(asset, $"Missing prefab at {path}");
            }

            string equipScene = XraiExampleSceneGenerator.GenerateEquipmentExample();
            string printerScene = XraiExampleSceneGenerator.GeneratePrinterExample();
            Assert.IsTrue(File.Exists(equipScene), equipScene);
            Assert.IsTrue(File.Exists(printerScene), printerScene);
        }
    }
}
