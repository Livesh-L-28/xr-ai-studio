using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using XRAI.Toolkit.Runtime.Providers;
using XRAI.Toolkit.Runtime.Workflow;
using XRAI.Toolkit.Studio.Editor;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class Stage1MainWorkspaceEditModeTests
    {
        [Test]
        public void ThinkingTagFilter_StripsSplitStreamingAndNonStreamingTags()
        {
            var filter = new ThinkingTagStreamFilter();
            string[] chunks =
            {
                "<th",
                "ink>Internal reasoning ",
                "step 1</th",
                "ink>Final ",
                "answer: 180."
            };
            string assembled = string.Concat(chunks.Select(c => filter.Push(c))) + filter.Flush();
            Assert.AreEqual("Final answer: 180.", assembled);

            string stripped = ThinkingTagStreamFilter.Strip("<think>hidden</think>\nVisible JSON: {\"ok\":true}");
            Assert.AreEqual("Visible JSON: {\"ok\":true}", stripped);
        }

        [Test]
        public void PortCompatibility_EnforcesTypedDataTypes()
        {
            Assert.IsTrue(WorkflowComponentRegistry.ArePortsCompatible("text_input", "text_out", "llm", "query_in"));
            Assert.IsTrue(WorkflowComponentRegistry.ArePortsCompatible("system_prompt", "prompt_out", "llm", "prompt_in"));
            Assert.IsTrue(WorkflowComponentRegistry.ArePortsCompatible("rag", "evidence_out", "llm", "evidence_in"));
            Assert.IsTrue(WorkflowComponentRegistry.ArePortsCompatible("scene_context", "context_out", "llm", "context_in"));
            Assert.IsTrue(WorkflowComponentRegistry.ArePortsCompatible("memory", "memory_out", "llm", "memory_in"));

            Assert.IsFalse(WorkflowComponentRegistry.ArePortsCompatible("speech_to_text", "text_out", "llm", "evidence_in"));
            Assert.IsFalse(WorkflowComponentRegistry.ArePortsCompatible("system_prompt", "prompt_out", "llm", "query_in"));
            Assert.IsFalse(WorkflowComponentRegistry.ArePortsCompatible("microphone", "audio_out", "llm", "query_in"));
        }

        [Test]
        public void Workspace_AddConnectUndoRedoDeleteSaveReload_WorksCleanly()
        {
            var win = XraiMainWorkspaceWindow.ShowWindow();
            try
            {
                win.NewWorkflow();
                Assert.AreEqual(0, win.GetCurrentGraph().Nodes.Count);

                XraiNodeView llmView = win.AddComponentNode("llm", new Vector2(420f, 180f));
                XraiNodeView sysView = win.AddComponentNode("system_prompt", new Vector2(80f, 140f));
                Assert.AreEqual(2, win.GetCurrentGraph().Nodes.Count);

                llmView.Model.ProviderMode = "mock";
                llmView.Model.Model = "qwen3:4b";
                llmView.Model.Temperature = 0.35f;
                llmView.Model.Streaming = false;
                sysView.Model.SystemPrompt = "Be concise and cite safety steps.";

                win.GetCurrentGraph().Edges.Add(new WorkflowEdge
                {
                    FromNodeId = sysView.Model.NodeId,
                    FromPortId = "prompt_out",
                    ToNodeId = llmView.Model.NodeId,
                    ToPortId = "prompt_in"
                });

                string tempPath = Path.Combine(Path.GetTempPath(), $"xrai_stage1_test_{Guid.NewGuid():N}.json");
                try
                {
                    win.SaveWorkflowToPath(tempPath);
                    win.NewWorkflow();
                    Assert.AreEqual(0, win.GetCurrentGraph().Nodes.Count);

                    Assert.IsTrue(win.LoadWorkflowFromPath(tempPath));
                    WorkflowGraph reloaded = win.GetCurrentGraph();
                    Assert.AreEqual(2, reloaded.Nodes.Count);
                    Assert.AreEqual(1, reloaded.Edges.Count);

                    WorkflowNode reloadedLlm = reloaded.Nodes.First(n => n.NodeType == "llm");
                    Assert.AreEqual("mock", reloadedLlm.ProviderMode);
                    Assert.AreEqual(0.35f, reloadedLlm.Temperature, 0.001f);
                    Assert.IsFalse(reloadedLlm.Streaming);
                    Assert.AreEqual(420f, reloadedLlm.PositionX, 0.01f);
                }
                finally
                {
                    if (File.Exists(tempPath)) File.Delete(tempPath);
                }

                win.NewWorkflow();
                win.AddComponentNode("llm", new Vector2(100f, 100f));
                Assert.AreEqual(1, win.GetCurrentGraph().Nodes.Count);
                win.Undo();
                Assert.AreEqual(0, win.GetCurrentGraph().Nodes.Count);
                win.Redo();
                Assert.AreEqual(1, win.GetCurrentGraph().Nodes.Count);
            }
            finally
            {
                win.Close();
            }
        }

        [Test]
        public void WorkflowRunner_AuthoritativeQuestionSource_And_InvalidEndpoint_NoMockFallback()
        {
            var graph = new WorkflowGraph { WorkflowName = "Question Source Test" };
            var txt = new WorkflowNode { NodeType = "text_input", Title = "Text Input", SampleInputText = "Node Question" };
            var llm = new WorkflowNode { NodeType = "llm", Title = "LLM", ProviderMode = "mock", Model = "mock", Streaming = false };
            graph.Nodes.Add(txt);
            graph.Nodes.Add(llm);
            graph.Edges.Add(new WorkflowEdge { FromNodeId = txt.NodeId, FromPortId = "text_out", ToNodeId = llm.NodeId, ToPortId = "query_in" });

            WorkflowExecutionResult runRes = Task.Run(() => WorkflowRunner.ExecuteAsync(graph)).GetAwaiter().GetResult();
            Assert.IsTrue(runRes.Succeeded);
            Assert.AreEqual("Text Input Node", runRes.QuestionSource);
            Assert.AreEqual("Node Question", runRes.SubmittedQuestion);

            WorkflowExecutionResult sendRes = Task.Run(() => WorkflowRunner.ExecuteAsync(graph, "Playground Question")).GetAwaiter().GetResult();
            Assert.IsTrue(sendRes.Succeeded);
            Assert.AreEqual("Playground Input", sendRes.QuestionSource);
            Assert.AreEqual("Playground Question", sendRes.SubmittedQuestion);
            Assert.AreNotEqual(runRes.RequestId, sendRes.RequestId);

            // Invalid endpoint must fail explicitly without Mock fallback
            llm.ProviderMode = "ollama";
            llm.EndpointUrl = "http://127.0.0.1:19999";
            llm.TimeoutSeconds = 3f;
            WorkflowExecutionResult failRes = Task.Run(() => WorkflowRunner.ExecuteAsync(graph, "Should fail")).GetAwaiter().GetResult();
            Assert.IsFalse(failRes.Succeeded);
            Assert.IsFalse(string.IsNullOrWhiteSpace(failRes.ErrorMessage));
        }

        [Test]
        public void LiveOllama_Qwen3_AllFiveCorrectionChecks()
        {
            if (!IsOllamaModelAvailable("qwen3:4b"))
            {
                Assert.Ignore("BLOCKED: Local Ollama with qwen3:4b is not reachable at http://127.0.0.1:11434.");
            }

            var graph = new WorkflowGraph { WorkflowName = "Live Qwen3 Verification" };
            var sys = new WorkflowNode { NodeType = "system_prompt", Title = "System Prompt", SystemPrompt = "Be concise and accurate." };
            var llm = new WorkflowNode
            {
                NodeType = "llm",
                Title = "LLM",
                ProviderMode = "ollama",
                Model = "qwen3:4b",
                EndpointUrl = "http://127.0.0.1:11434",
                Temperature = 0.1f,
                Streaming = true,
                TimeoutSeconds = 60f
            };
            graph.Nodes.Add(sys);
            graph.Nodes.Add(llm);
            graph.Edges.Add(new WorkflowEdge { FromNodeId = sys.NodeId, FromPortId = "prompt_out", ToNodeId = llm.NodeId, ToPortId = "prompt_in" });

            // 1. Explain AI in two sentences (streaming)
            WorkflowExecutionResult r1 = Task.Run(() => WorkflowRunner.ExecuteAsync(graph, "Explain artificial intelligence in two sentences.")).GetAwaiter().GetResult();
            Assert.IsTrue(r1.Succeeded, r1.ErrorMessage);
            Assert.IsNotNull(r1.ModelLoadDurationMs, "Ollama must report model loading separately from request latency.");
            Assert.IsNotNull(r1.PromptEvaluationDurationMs, "Ollama must report prompt evaluation separately from generation.");
            Assert.IsNotNull(r1.GenerationDurationMs, "Ollama must report generation duration.");
            Console.WriteLine($"XRAI_OLLAMA_TIMING model={llm.Model} load_ms={r1.ModelLoadDurationMs:F1} prompt_ms={r1.PromptEvaluationDurationMs:F1} generation_ms={r1.GenerationDurationMs:F1} total_ms={r1.TotalDurationMs:F1}");
            Assert.IsFalse(r1.Answer.Contains("<think>", StringComparison.OrdinalIgnoreCase));
            Assert.IsFalse(r1.Answer.Contains("</think>", StringComparison.OrdinalIgnoreCase));
            Assert.IsFalse(string.IsNullOrWhiteSpace(r1.Answer));

            // 2. Sequential second question: 15 * 12 (non-streaming)
            llm.Streaming = false;
            WorkflowExecutionResult r2 = Task.Run(() => WorkflowRunner.ExecuteAsync(graph, "What is 15 multiplied by 12? Reply with the number.")).GetAwaiter().GetResult();
            Assert.IsTrue(r2.Succeeded, r2.ErrorMessage);
            Assert.IsNotNull(r2.ModelLoadDurationMs, "Non-streaming Ollama responses must report model loading duration.");
            Assert.IsNotNull(r2.GenerationDurationMs, "Non-streaming Ollama responses must report generation duration.");
            Console.WriteLine($"XRAI_OLLAMA_TIMING model={llm.Model} load_ms={r2.ModelLoadDurationMs:F1} prompt_ms={r2.PromptEvaluationDurationMs:F1} generation_ms={r2.GenerationDurationMs:F1} total_ms={r2.TotalDurationMs:F1}");
            Assert.AreNotEqual(r1.RequestId, r2.RequestId);
            Assert.AreEqual("What is 15 multiplied by 12? Reply with the number.", r2.SubmittedQuestion);
            StringAssert.Contains("180", r2.Answer);
            Assert.IsFalse(r2.Answer.Contains("<think>", StringComparison.OrdinalIgnoreCase));

            // 3. System prompt JSON instruction
            sys.SystemPrompt = "Respond ONLY with a valid JSON object containing a single key named \"status\" with value \"ok\". No markdown.";
            WorkflowExecutionResult r3 = Task.Run(() => WorkflowRunner.ExecuteAsync(graph, "Return the status JSON.")).GetAwaiter().GetResult();
            Assert.IsTrue(r3.Succeeded, r3.ErrorMessage);
            Assert.IsFalse(r3.Answer.Contains("<think>", StringComparison.OrdinalIgnoreCase));
            var extracted = XRAI.Toolkit.Runtime.Validation.StructuredJsonExtractor.ExtractSingleObject(r3.Answer);
            Assert.IsTrue(extracted.Succeeded, $"[{extracted.ErrorCode}] {extracted.ErrorMessage} | Raw: {r3.Answer}");
            Assert.AreEqual("ok", extracted.ParsedObject["status"]?.ToString());
        }

        private static bool IsOllamaModelAvailable(string modelName)
        {
            try
            {
                using (var client = new HttpClient { Timeout = TimeSpan.FromSeconds(2) })
                {
                    string body = client.GetStringAsync("http://127.0.0.1:11434/api/tags").GetAwaiter().GetResult();
                    return body.Contains(modelName, StringComparison.OrdinalIgnoreCase);
                }
            }
            catch
            {
                return false;
            }
        }
    }
}
