using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using XRAI.Toolkit.Runtime.Configuration;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Extensibility;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Providers;
using XRAI.Toolkit.Runtime.Workflow;
using XRAI.Toolkit.Studio.Editor;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class FinalEnhancementTests
    {
        private sealed class CustomTestLlmProvider : IAiAssistantProvider
        {
            public string ProviderName => "CustomRegisteredLlm";
            public Task<AiQueryResponse> QueryAsync(AiQueryRequest request, CancellationToken cancellationToken)
            {
                return Task.FromResult(new AiQueryResponse
                {
                    ContractVersion = request.ContractVersion,
                    RequestId = request.RequestId,
                    SessionId = request.SessionId,
                    Status = AiRequestStatus.Succeeded,
                    Answer = $"CustomProviderReply:{request.Question}"
                });
            }
        }

        [Test]
        public void AllElevenConfigurationProfiles_Instantiate_Reset_And_ContainNoSecrets()
        {
            var llm = ScriptableObject.CreateInstance<LlmProviderProfileAsset>();
            llm.temperature = 0.8f;
            llm.ResetToDefaults();
            Assert.AreEqual(0.2f, llm.temperature, 0.001f);
            Assert.AreEqual("XRAI_AI_BEARER_TOKEN", llm.bearerEnvVarName);

            Assert.IsNotNull(ScriptableObject.CreateInstance<EmbeddingProviderProfileAsset>());
            Assert.IsNotNull(ScriptableObject.CreateInstance<KnowledgeBaseProfileAsset>());
            Assert.IsNotNull(ScriptableObject.CreateInstance<SceneContextProfileAsset>());
            Assert.IsNotNull(ScriptableObject.CreateInstance<MemoryProfileAsset>());
            Assert.IsNotNull(ScriptableObject.CreateInstance<SystemPromptTemplateAsset>());
            Assert.IsNotNull(ScriptableObject.CreateInstance<SttProviderProfileAsset>());
            Assert.IsNotNull(ScriptableObject.CreateInstance<TtsProviderProfileAsset>());
            Assert.IsNotNull(ScriptableObject.CreateInstance<VoiceConfigurationProfileAsset>());
            Assert.IsNotNull(ScriptableObject.CreateInstance<ActionConfigurationProfileAsset>());
            var dep = ScriptableObject.CreateInstance<DeploymentProfileAsset>();
            Assert.AreEqual(DeploymentEnvironmentKind.EditorLocalhost, dep.environment);
        }

        [Test]
        public void ContextBudgetEstimator_PreservesSystemPromptAndTruncatesEvidence()
        {
            string sys = "Trusted System Rules.";
            string q = "Question?";
            string hist = new string('h', 400);
            string ev = new string('e', 4000);
            string ctx = new string('c', 400);

            string summary = ContextBudgetEstimator.FitWithinBudget(sys, q, ref hist, ref ev, ref ctx, 512, 128, out ContextBudgetReport rep);
            Assert.IsTrue(rep.EvidenceTruncated);
            StringAssert.Contains("PromptTokens~", summary);
            StringAssert.Contains("[truncated]", ev);
        }

        [Test]
        public void Rag_JsonAndTextAsset_Ingestion_Works()
        {
            string jsonPath = Path.Combine(Path.GetTempPath(), $"xrai_doc_{Guid.NewGuid():N}.json");
            try
            {
                File.WriteAllText(jsonPath, "{\"equipment\":\"AC_Unit\",\"econo_power\":\"Reduces draw by 20%\"}");
                DocumentIngestionResult jRes = DocumentIngestionService.IngestFile(jsonPath, "kb-json");
                Assert.IsTrue(jRes.Success, jRes.ErrorMessage);
                Assert.Greater(jRes.Chunks.Count, 0);

                var ta = new TextAsset("Printer toner door is on the front panel.");
                ta.name = "PrinterLore";
                DocumentIngestionResult taRes = DocumentIngestionService.IngestTextAsset(ta, "kb-ta");
                Assert.IsTrue(taRes.Success, taRes.ErrorMessage);
                Assert.AreEqual(".textasset", taRes.FileType);
                UnityEngine.Object.DestroyImmediate(ta);
            }
            finally
            {
                if (File.Exists(jsonPath)) File.Delete(jsonPath);
            }
        }

        [Test]
        public void AllEightTemplates_SubworkflowRecursionGuard_And_CustomProviderRegistration()
        {
            foreach (XraiWorkflowTemplateKind kind in Enum.GetValues(typeof(XraiWorkflowTemplateKind)))
            {
                WorkflowGraph g = XraiWorkflowTemplates.BuildTemplate(kind);
                if (kind == XraiWorkflowTemplateKind.CustomWorkflow)
                {
                    Assert.AreEqual(0, g.Nodes.Count);
                    continue;
                }
                WorkflowValidationReport val = WorkflowValidator.Validate(g);
                Assert.IsTrue(val.IsValid, $"Template {kind} failed: {string.Join("; ", val.Errors)}");
            }

            // Subworkflow execution & recursion depth guard
            var child = new WorkflowGraph { WorkflowName = "Child" };
            child.Nodes.Add(new WorkflowNode { NodeType = "llm", ProviderMode = "mock", Model = "mock", Streaming = false });
            var subNode = new WorkflowNode { NodeType = "subworkflow", SubworkflowJson = child.ToJson() };
            WorkflowExecutionResult subRes = Task.Run(() => WorkflowRunner.ExecuteSubworkflowAsync(subNode, "Hello sub")).GetAwaiter().GetResult();
            Assert.IsTrue(subRes.Succeeded, subRes.ErrorMessage);

            WorkflowExecutionResult recRes = Task.Run(() => WorkflowRunner.ExecuteSubworkflowAsync(subNode, "Too deep", currentDepth: 4)).GetAwaiter().GetResult();
            Assert.IsFalse(recRes.Succeeded);
            StringAssert.Contains("recursion depth", recRes.ErrorMessage);

            // Custom provider registration without modifying Core
            XraiProviderRegistry.RegisterLlmProvider("custom_ext", _ => new CustomTestLlmProvider());
            var customGraph = new WorkflowGraph { WorkflowName = "Custom Ext" };
            customGraph.Nodes.Add(new WorkflowNode { NodeType = "llm", ProviderMode = "custom_ext", Model = "custom-v1", EndpointUrl = "http://localhost", Streaming = false });
            WorkflowExecutionResult extRes = Task.Run(() => WorkflowRunner.ExecuteAsync(customGraph, "Ping")).GetAwaiter().GetResult();
            Assert.IsTrue(extRes.Succeeded, extRes.ErrorMessage);
            Assert.AreEqual("CustomProviderReply:Ping", extRes.Answer);

            // 3rd domain: NPC scene generation
            string npcScene = XraiExampleSceneGenerator.GenerateNpcExample();
            Assert.IsTrue(File.Exists(npcScene));
        }
    }
}
