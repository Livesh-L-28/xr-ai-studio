using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using XRAI.Toolkit.Runtime;
using XRAI.Toolkit.Runtime.Actions;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Configuration;
using XRAI.Toolkit.Studio.Editor;
using XRAI.Toolkit.Runtime.Evaluation;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Memory;
using XRAI.Toolkit.Runtime.Workflow;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class FinalClosureAcceptanceTests
    {
        [Test]
        public void LiveOllama_AllMiniLm22m_SemanticAndHybridRetrieval_And_Qwen3Grounded()
        {
            if (!IsOllamaModelPresent("all-minilm:22m") || !IsOllamaModelPresent("qwen3:4b"))
            {
                Assert.Ignore("BLOCKED: Ollama all-minilm:22m or qwen3:4b not available.");
            }

            string docPath = Path.Combine(Path.GetTempPath(), $"xrai_live_emb_{Guid.NewGuid():N}.txt");
            try
            {
                File.WriteAllText(docPath,
                    "Econo Power Button reduces peak electrical consumption by 20 percent during steady cooling.\n" +
                    "Toner Door is located on the front panel of the office printer.");

                var g = new WorkflowGraph { WorkflowName = "Live Semantic & Hybrid RAG" };
                var txt = new WorkflowNode { NodeType = "text_input", Title = "Text", SampleInputText = "What exact percent does Econo Power Button reduce peak electrical consumption by? State the number and unit." };
                var rag = new WorkflowNode
                {
                    NodeType = "rag",
                    Title = "RAG",
                    DocumentPath = docPath,
                    KnowledgeBaseId = "kb-live-emb",
                    RetrievalMode = "hybrid",
                    EmbeddingModel = "all-minilm:22m",
                    TopK = 2
                };
                var llm = new WorkflowNode
                {
                    NodeType = "llm",
                    Title = "LLM",
                    ProviderMode = "ollama",
                    Model = "qwen3:4b",
                    EndpointUrl = "http://127.0.0.1:11434",
                    Temperature = 0.1f,
                    SystemPrompt = "Answer directly from the supplied retrieved evidence. Preserve the exact numeric value and unit that answer the question.",
                    Streaming = false,
                    TimeoutSeconds = 60f
                };
                g.Nodes.Add(txt);
                g.Nodes.Add(rag);
                g.Nodes.Add(llm);
                g.Edges.Add(new WorkflowEdge { FromNodeId = txt.NodeId, FromPortId = "text_out", ToNodeId = llm.NodeId, ToPortId = "query_in" });
                g.Edges.Add(new WorkflowEdge { FromNodeId = rag.NodeId, FromPortId = "evidence_out", ToNodeId = llm.NodeId, ToPortId = "evidence_in" });

                var workflowAsset = ScriptableObject.CreateInstance<WorkflowAsset>();
                var embeddingProfile = ScriptableObject.CreateInstance<EmbeddingProviderProfileAsset>();
                try
                {
                    workflowAsset.name = "Live Semantic & Hybrid RAG";
                    workflowAsset.SaveGraph(g);
                    embeddingProfile.providerType = "ollama";
                    embeddingProfile.endpointUrl = "http://127.0.0.1:11434";
                    embeddingProfile.model = "all-minilm:22m";
                    var semanticCases = new[]
                    {
                        new RagSemanticEvaluationCase
                        {
                            CaseId = "live-econo-power",
                            Question = "What exact percent does Econo Power Button reduce peak electrical consumption by? State the number and unit.",
                            ReferenceAnswer = "20 percent.",
                            RequiredFacts = { new RagRequiredFact { FactId = "energy-reduction", AcceptedPhrases = { "20 percent", "20%", "one fifth" } } }
                        }
                    };
                    RagSemanticEvaluationDatasetReport report = Task.Run(() => XraiAdvancedManagementOperations.EvaluateRagWorkflowAsync(
                        workflowAsset, semanticCases, embeddingProfile, 0.68, CancellationToken.None)).GetAwaiter().GetResult();
                    Assert.AreEqual(1, report.Total);
                    Assert.AreEqual(1, report.Passed, string.Join(" | ", report.Outcomes[0].Evaluation.FailureReasons) + " Answer=" + report.Outcomes[0].ActualAnswer);
                    Assert.IsTrue(report.Outcomes[0].WorkflowSucceeded, report.Outcomes[0].WorkflowFailure);
                    Assert.IsTrue(report.Outcomes[0].Evaluation.SemanticAnswerCorrect);
                    Assert.IsTrue(report.Outcomes[0].Evaluation.EvidenceSupportsReference);
                    Assert.IsTrue(report.Outcomes[0].Evaluation.CitationsResolve);
                    TestContext.Progress.WriteLine($"XRAI_RAG_MANAGER_SEMANTIC total={report.Total} passed={report.Passed} answer_similarity={report.Outcomes[0].Evaluation.AnswerSimilarity:F3} evidence_similarity={report.Outcomes[0].Evaluation.EvidenceSupportSimilarity:F3} answer={report.Outcomes[0].ActualAnswer}");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(workflowAsset);
                    UnityEngine.Object.DestroyImmediate(embeddingProfile);
                }
            }
            finally
            {
                if (File.Exists(docPath)) File.Delete(docPath);
            }
        }

        [Test]
        public void TextTemplate_JsonParser_Branch_And_ConcurrentAtomicActionDeduplication()
        {
            var g = new WorkflowGraph { WorkflowName = "Template + JSON + Branch" };
            var txt = new WorkflowNode { NodeType = "text_input", Title = "Text", SampleInputText = "power_btn" };
            var tpl = new WorkflowNode { NodeType = "text_template", Title = "Template", TextTemplateFormat = "Inspect: {query}" };
            var llm = new WorkflowNode { NodeType = "llm", Title = "LLM", ProviderMode = "mock", Model = "mock", Streaming = false };
            var branch = new WorkflowNode { NodeType = "branch", Title = "Branch", ConditionOperator = "not_empty" };
            g.Nodes.AddRange(new[] { txt, tpl, llm, branch });
            g.Edges.Add(new WorkflowEdge { FromNodeId = txt.NodeId, FromPortId = "text_out", ToNodeId = tpl.NodeId, ToPortId = "query_in" });
            g.Edges.Add(new WorkflowEdge { FromNodeId = tpl.NodeId, FromPortId = "text_out", ToNodeId = llm.NodeId, ToPortId = "query_in" });
            g.Edges.Add(new WorkflowEdge { FromNodeId = llm.NodeId, FromPortId = "text_out", ToNodeId = branch.NodeId, ToPortId = "value_in" });

            WorkflowExecutionResult res = Task.Run(() => WorkflowRunner.ExecuteAsync(g)).GetAwaiter().GetResult();
            Assert.IsTrue(res.Succeeded, res.ErrorMessage);
            Assert.AreEqual("Inspect: power_btn", res.SubmittedQuestion);
            Assert.IsTrue(res.Traces.Any(t => t.NodeTitle == "Branch" && t.Status == "Succeeded"));

            // Concurrent atomic action deduplication
            int calls = 0;
            var reg = new AiActionRegistry();
            reg.Register(new AiActionDefinition
            {
                ActionId = "toggle_power",
                TargetObjectId = "power_btn",
                Handler = _ => Interlocked.Increment(ref calls)
            });
            var prof = new EvaluationProfile { AllowedActions = { "toggle_power" }, AllowedTargetObjects = { "power_btn" } };

            Task<AiActionExecutionResult>[] tasks = Enumerable.Range(0, 8)
                .Select(_ => Task.Run(() => reg.ExecuteOnceForRequest("req-atomic-1", new ProposedAction { ActionId = "toggle_power", TargetObjectId = "power_btn" }, prof)))
                .ToArray();
            Task.WaitAll(tasks);

            Assert.AreEqual(1, calls);
            Assert.AreEqual(1, tasks.Count(t => t.Result.Executed));
            Assert.AreEqual(7, tasks.Count(t => t.Result.Rejected));
        }

        [Test]
        public void ConcurrentSessionMemory_Isolation_And_FailedTurnNotCommitted()
        {
            SessionMemoryStore.ResetAll();
            Parallel.For(0, 20, i =>
            {
                string sid = i % 2 == 0 ? "sess-A" : "sess-B";
                SessionMemoryStore.AppendTurn(sid, "user", $"msg-{i}", 20);
            });
            Assert.AreEqual(10, SessionMemoryStore.GetTurns("sess-A").Count);
            Assert.AreEqual(10, SessionMemoryStore.GetTurns("sess-B").Count);
            Assert.IsTrue(SessionMemoryStore.GetTurns("sess-A").All(t => int.Parse(t.Content.Split('-')[1]) % 2 == 0));

            // Failed workflow must NOT commit to memory
            var g = new WorkflowGraph { WorkflowName = "Fail No Commit" };
            var mem = new WorkflowNode { NodeType = "memory", Title = "Memory", SessionId = "sess-fail-check" };
            var llm = new WorkflowNode { NodeType = "llm", Title = "LLM", ProviderMode = "ollama", EndpointUrl = "http://127.0.0.1:19997", TimeoutSeconds = 2f, Streaming = false };
            g.Nodes.Add(mem);
            g.Nodes.Add(llm);
            g.Edges.Add(new WorkflowEdge { FromNodeId = mem.NodeId, FromPortId = "memory_out", ToNodeId = llm.NodeId, ToPortId = "memory_in" });

            WorkflowExecutionResult failRes = Task.Run(() => WorkflowRunner.ExecuteAsync(g, "Should not commit")).GetAwaiter().GetResult();
            Assert.IsFalse(failRes.Succeeded);
            Assert.AreEqual(0, SessionMemoryStore.GetTurns("sess-fail-check").Count);
        }

        [Test]
        public void WorkflowDoctor_QuickFixIdempotency_And_CompatibilityMatrix()
        {
            var g = new WorkflowGraph { WorkflowName = "Doctor Idempotency" };
            var t1 = new WorkflowNode { NodeType = "text_input", Title = "T1", SampleInputText = "Q" };
            var stt = new WorkflowNode { NodeType = "speech_to_text", Title = "STT" };
            var llm = new WorkflowNode { NodeType = "llm", Title = "LLM", ProviderMode = "mock", Model = "mock", Streaming = false };
            g.Nodes.AddRange(new[] { t1, stt, llm });
            g.Edges.Add(new WorkflowEdge { FromNodeId = t1.NodeId, FromPortId = "text_out", ToNodeId = llm.NodeId, ToPortId = "query_in" });
            g.Edges.Add(new WorkflowEdge { FromNodeId = stt.NodeId, FromPortId = "text_out", ToNodeId = llm.NodeId, ToPortId = "query_in" });

            Assert.IsTrue(WorkflowDoctorService.ApplyQuickFix(g, "insert_input_router"));
            Assert.IsFalse(WorkflowDoctorService.ApplyQuickFix(g, "insert_input_router")); // idempotent

            // Verify compatibility matrix generation from registered ports
            int compatiblePairs = 0;
            foreach (ComponentNodeDefinition src in WorkflowComponentRegistry.All.Where(d => !d.IsUiPrefab))
            {
                foreach (PortDefinition outP in src.Ports.Where(p => p.Direction == PortDirection.Output))
                {
                    foreach (ComponentNodeDefinition dst in WorkflowComponentRegistry.All.Where(d => !d.IsUiPrefab))
                    {
                        foreach (PortDefinition inP in dst.Ports.Where(p => p.Direction == PortDirection.Input))
                        {
                            if (WorkflowComponentRegistry.ArePortsCompatible(src.TypeId, outP.PortId, dst.TypeId, inP.PortId))
                                compatiblePairs++;
                        }
                    }
                }
            }
            Assert.Greater(compatiblePairs, 10);
            Debug.Log($"[XRAI] PortCompatibilityMatrix compatiblePairs={compatiblePairs}, MicrophoneDevices={Microphone.devices?.Length ?? 0}");
        }

        private static bool IsOllamaModelPresent(string modelName)
        {
            try
            {
                using (var client = new HttpClient { Timeout = TimeSpan.FromSeconds(2) })
                {
                    string json = client.GetStringAsync("http://127.0.0.1:11434/api/tags").GetAwaiter().GetResult();
                    return json.Contains(modelName, StringComparison.OrdinalIgnoreCase);
                }
            }
            catch { return false; }
        }
    }
}
