using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using XRAI.Toolkit.Runtime.Voice;
using XRAI.Toolkit.Runtime.Workflow;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class InputRouterTests
    {
        private static (WorkflowGraph graph, WorkflowNode router, WorkflowNode textNode, WorkflowNode sttNode, WorkflowNode ragNode, WorkflowNode llmNode)
            BuildRoutedGraph(string sttUrl, string docPath)
        {
            var g = new WorkflowGraph { WorkflowName = "Input Router Test" };
            var textNode = new WorkflowNode { NodeType = "text_input", Title = "Text Input", SampleInputText = "How do I toggle econo power?" };
            var sttNode = new WorkflowNode { NodeType = "speech_to_text", Title = "Speech to Text", SttEndpointUrl = sttUrl, Language = "en" };
            var router = new WorkflowNode { NodeType = "input_router", Title = "Input Router", InputRoutingMode = "automatic" };
            var ragNode = new WorkflowNode { NodeType = "rag", Title = "RAG", DocumentPath = docPath, KnowledgeBaseId = "kb-router", RetrievalMode = "lexical" };
            var llmNode = new WorkflowNode { NodeType = "llm", Title = "LLM", ProviderMode = "mock", Model = "mock", Streaming = false };

            g.Nodes.Add(textNode);
            g.Nodes.Add(sttNode);
            g.Nodes.Add(router);
            g.Nodes.Add(ragNode);
            g.Nodes.Add(llmNode);

            // Wire Text -> Router, STT -> Router
            g.Edges.Add(new WorkflowEdge { FromNodeId = textNode.NodeId, FromPortId = "text_out", ToNodeId = router.NodeId, ToPortId = "text_query_in" });
            g.Edges.Add(new WorkflowEdge { FromNodeId = sttNode.NodeId, FromPortId = "text_out", ToNodeId = router.NodeId, ToPortId = "voice_query_in" });
            // Wire Router.Active Query -> BOTH RAG.Query and LLM.Query
            g.Edges.Add(new WorkflowEdge { FromNodeId = router.NodeId, FromPortId = "active_query_out", ToNodeId = ragNode.NodeId, ToPortId = "query_in" });
            g.Edges.Add(new WorkflowEdge { FromNodeId = router.NodeId, FromPortId = "active_query_out", ToNodeId = llmNode.NodeId, ToPortId = "query_in" });
            g.Edges.Add(new WorkflowEdge { FromNodeId = ragNode.NodeId, FromPortId = "evidence_out", ToNodeId = llmNode.NodeId, ToPortId = "evidence_in" });

            return (g, router, textNode, sttNode, ragNode, llmNode);
        }

        [Test]
        public void InputRouter_SupportsPortConnectionsToBothRagAndLlm_AndSerialization()
        {
            Assert.IsTrue(WorkflowComponentRegistry.ArePortsCompatible("text_input", "text_out", "input_router", "text_query_in"));
            Assert.IsTrue(WorkflowComponentRegistry.ArePortsCompatible("speech_to_text", "text_out", "input_router", "voice_query_in"));
            Assert.IsTrue(WorkflowComponentRegistry.ArePortsCompatible("input_router", "active_query_out", "rag", "query_in"));
            Assert.IsTrue(WorkflowComponentRegistry.ArePortsCompatible("input_router", "active_query_out", "llm", "query_in"));

            var (g, router, _, _, _, _) = BuildRoutedGraph("http://127.0.0.1:19001/stt", string.Empty);
            router.InputRoutingMode = "voice_only";
            WorkflowGraph reloaded = WorkflowGraph.FromJson(g.ToJson());
            Assert.AreEqual("voice_only", reloaded.Nodes.First(n => n.NodeType == "input_router").InputRoutingMode);
        }

        [Test]
        public void InputRouter_TextOnly_VoiceOnly_Alternating_Missing_SttFail_And_RagPropagation()
        {
            string docPath = Path.Combine(Path.GetTempPath(), $"xrai_router_doc_{Guid.NewGuid():N}.txt");
            File.WriteAllText(docPath, "Press econo_btn to save power. Press toner_door to inspect printer.");
            byte[] wav = WavUtility.EncodePcm16Wav(new[] { 0.1f, -0.1f, 0.2f }, 1, 16000);

            int sttHits = 0;
            bool failNextStt = false;
            string nextTranscript = "Inspect toner_door";

            using (var listener = new HttpListener())
            {
                int port = 18962;
                listener.Prefixes.Add($"http://127.0.0.1:{port}/");
                listener.Start();

                var cts = new CancellationTokenSource();
                Task serverLoop = Task.Run(async () =>
                {
                    while (!cts.IsCancellationRequested)
                    {
                        try
                        {
                            HttpListenerContext ctx = await listener.GetContextAsync();
                            sttHits++;
                            if (failNextStt)
                            {
                                ctx.Response.StatusCode = 500;
                            }
                            else
                            {
                                byte[] buf = Encoding.UTF8.GetBytes($"{{\"text\":\"{nextTranscript}\"}}");
                                ctx.Response.ContentType = "application/json";
                                await ctx.Response.OutputStream.WriteAsync(buf, 0, buf.Length);
                            }
                            ctx.Response.Close();
                        }
                        catch { break; }
                    }
                });

                try
                {
                    var (g, router, textNode, _, _, _) = BuildRoutedGraph($"http://127.0.0.1:{port}/stt", docPath);

                    // 1. Text Only: even if audio is passed, STT must NOT be called
                    router.InputRoutingMode = "text_only";
                    WorkflowExecutionResult rTextOnly = Task.Run(() => WorkflowRunner.ExecuteAsync(g, audioOverrideWav: wav)).GetAwaiter().GetResult();
                    Assert.IsTrue(rTextOnly.Succeeded, rTextOnly.ErrorMessage);
                    Assert.AreEqual(0, sttHits);
                    Assert.AreEqual("How do I toggle econo power?", rTextOnly.SubmittedQuestion);
                    Assert.Greater(rTextOnly.Citations.Count, 0, "RAG should receive active text query and return citations.");

                    // 2. Voice Only: even if promptOverride is passed, Text is ignored and STT runs
                    router.InputRoutingMode = "voice_only";
                    WorkflowExecutionResult rVoiceOnly = Task.Run(() => WorkflowRunner.ExecuteAsync(g, promptOverride: "Ignored text", audioOverrideWav: wav)).GetAwaiter().GetResult();
                    Assert.IsTrue(rVoiceOnly.Succeeded, rVoiceOnly.ErrorMessage);
                    Assert.AreEqual(1, sttHits);
                    Assert.AreEqual("Inspect toner_door", rVoiceOnly.SubmittedQuestion);
                    Assert.Greater(rVoiceOnly.Citations.Count, 0, "RAG should receive active voice query and return citations.");

                    // 3. Alternating in Automatic mode (Text -> Voice -> Text) without stale reuse
                    router.InputRoutingMode = "automatic";
                    WorkflowExecutionResult a1 = Task.Run(() => WorkflowRunner.ExecuteAsync(g, promptOverride: "Check econo_btn")).GetAwaiter().GetResult();
                    Assert.IsTrue(a1.Succeeded);
                    Assert.AreEqual(1, sttHits); // still 1, STT not called
                    Assert.AreEqual("Check econo_btn", a1.SubmittedQuestion);
                    Assert.IsFalse(a1.Traces.Any(t => t.NodeTitle == "Speech to Text"));

                    nextTranscript = "Check power";
                    WorkflowExecutionResult a2 = Task.Run(() => WorkflowRunner.ExecuteAsync(g, audioOverrideWav: wav)).GetAwaiter().GetResult();
                    Assert.IsTrue(a2.Succeeded);
                    Assert.AreEqual(2, sttHits);
                    Assert.AreEqual("Check power", a2.SubmittedQuestion);
                    Assert.AreNotEqual(a1.RequestId, a2.RequestId);
                    Assert.IsFalse(a2.Traces.Any(t => t.NodeTitle == "Text Input"));

                    // 4. Missing input in Voice Only mode (no audio)
                    router.InputRoutingMode = "voice_only";
                    WorkflowExecutionResult rMissing = Task.Run(() => WorkflowRunner.ExecuteAsync(g)).GetAwaiter().GetResult();
                    Assert.IsFalse(rMissing.Succeeded);
                    StringAssert.Contains("No recorded voice audio", rMissing.ErrorMessage);

                    // 5. STT failure stops workflow cleanly without calling LLM
                    failNextStt = true;
                    WorkflowExecutionResult rSttFail = Task.Run(() => WorkflowRunner.ExecuteAsync(g, audioOverrideWav: wav)).GetAwaiter().GetResult();
                    Assert.IsFalse(rSttFail.Succeeded);
                    Assert.IsFalse(rSttFail.Traces.Any(t => t.NodeTitle == "LLM" && t.Status == "Succeeded"));

                    // 6. Missing text input in Automatic mode when text node is blank and no audio
                    router.InputRoutingMode = "automatic";
                    textNode.SampleInputText = string.Empty;
                    WorkflowExecutionResult rNoInput = Task.Run(() => WorkflowRunner.ExecuteAsync(g)).GetAwaiter().GetResult();
                    Assert.IsFalse(rNoInput.Succeeded);
                }
                finally
                {
                    cts.Cancel();
                    listener.Stop();
                    if (File.Exists(docPath)) File.Delete(docPath);
                }
            }
        }
    }
}
