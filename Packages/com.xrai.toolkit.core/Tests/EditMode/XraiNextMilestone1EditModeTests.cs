using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Extensibility;
using XRAI.Toolkit.Runtime.Templates;
using XRAI.Toolkit.Runtime.Workflow;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiNextMilestone1EditModeTests
    {
        private sealed class FakeLlmProvider : IAiAssistantProvider
        {
            private readonly string _reply;
            public FakeLlmProvider(string reply) { _reply = reply; }
            public string ProviderName => "fake_llm";
            public Task<AiQueryResponse> QueryAsync(AiQueryRequest request, CancellationToken cancellationToken)
            {
                return Task.FromResult(new AiQueryResponse { Status = AiRequestStatus.Succeeded, Answer = _reply });
            }
        }

        [Test]
        public void CapabilityCatalog_ContainsDefaultProviders()
        {
            Assert.IsTrue(XraiCapabilityCatalog.TryGet("mock", out var mock));
            Assert.IsTrue(mock.IsLocal);
            Assert.IsTrue(XraiCapabilityCatalog.TryGet("ollama", out var ollama));
            Assert.IsTrue(ollama.SupportsStreaming);
            Assert.IsTrue(XraiCapabilityCatalog.TryGet("openai_compatible", out var oai));
            Assert.IsTrue(oai.RequiresApiKey);
        }

        [Test]
        public void SchemaRegistry_AllAvailableTemplatesAreValid()
        {
            int availableCount = 0;
            int unavailableCount = 0;
            foreach (var tpl in ApplicationTemplateRegistry.GetAll())
            {
                if (tpl.IsAvailable)
                {
                    availableCount++;
                    var graph = ApplicationTemplateRegistry.Build(tpl.TemplateId);
                    var report = WorkflowNodeSchemaRegistry.ValidateGraph(graph, requireHumanConfirmationForActions: true);
                    Assert.IsTrue(report.IsValid, $"Template '{tpl.TemplateId}' failed validation: {report.ErrorCount} errors");
                }
                else
                {
                    unavailableCount++;
                    Assert.IsNotEmpty(tpl.UnavailableReason);
                    Assert.Throws<System.InvalidOperationException>(() => ApplicationTemplateRegistry.Build(tpl.TemplateId));
                }
            }
            Assert.AreEqual(13, availableCount);
            Assert.AreEqual(0, unavailableCount);
        }

        [Test]
        public void SchemaRegistry_StrictlyRejectsUnconfirmedSensitiveAction()
        {
            var g = new WorkflowGraph { WorkflowName = "Unsafe" };
            var sv = new WorkflowNode { NodeType = "structured_validation", Title = "SV" };
            var act = new WorkflowNode { NodeType = "approved_action", Title = "Action" };
            g.Nodes.AddRange(new[] { sv, act });
            g.Edges.Add(new WorkflowEdge { FromNodeId = sv.NodeId, FromPortId = "structured_out", ToNodeId = act.NodeId, ToPortId = "structured_in" });

            var report = WorkflowNodeSchemaRegistry.ValidateGraph(g, requireHumanConfirmationForActions: true);
            Assert.IsFalse(report.IsValid);
            Assert.IsTrue(report.Issues.Exists(i => i.Code == "UNCONFIRMED_SENSITIVE_ACTION"));
        }

        [Test]
        public void SchemaRegistry_RejectsUnknownNodeAndIncompatiblePorts()
        {
            var g = new WorkflowGraph { WorkflowName = "Invalid" };
            var a = new WorkflowNode { NodeType = "text_input", Title = "A" };
            var b = new WorkflowNode { NodeType = "nonexistent_node", Title = "B" };
            var c = new WorkflowNode { NodeType = "audio_output", Title = "C" };
            g.Nodes.AddRange(new[] { a, b, c });
            g.Edges.Add(new WorkflowEdge { FromNodeId = a.NodeId, FromPortId = "text_out", ToNodeId = c.NodeId, ToPortId = "audio_in" });

            var report = WorkflowNodeSchemaRegistry.ValidateGraph(g);
            Assert.IsFalse(report.IsValid);
            Assert.IsTrue(report.Issues.Exists(i => i.Code == "UNKNOWN_NODE_TYPE"));
            Assert.IsTrue(report.Issues.Exists(i => i.Code == "INCOMPATIBLE_PORTS"));
        }

        [Test]
        public void MigrationService_MigratesLegacyJsonCleanly()
        {
            var original = ApplicationTemplateRegistry.Build("ai_chatbot");
            string json = original.ToJson();
            var result = WorkflowMigrationService.MigrateFromJson(json);

            Assert.IsTrue(result.Migrated);
            Assert.AreEqual("2.0.0", result.TargetVersion);
            Assert.IsNotNull(result.Graph);
            Assert.AreEqual(original.Nodes.Count, result.Graph.Nodes.Count);
        }

        [Test]
        public void NaturalLanguageGenerator_DeterministicMatch_ProducesValidGraph()
        {
            var proposal = NaturalLanguageWorkflowGenerator.ProposeFromPrompt("Build a voice assistant for hands-free help");
            Assert.AreEqual("deterministic_template_match", proposal.GenerationMode);
            Assert.AreEqual("voice_assistant", proposal.SelectedTemplateId);
            Assert.IsTrue(proposal.IsApprovedForApply);
        }

        [Test]
        public async Task NaturalLanguageGenerator_LlmMode_RejectsInvalidJson()
        {
            var fake = new FakeLlmProvider("not json at all");
            var proposal = await NaturalLanguageWorkflowGenerator.ProposeWithLlmAsync("make a chatbot", fake);
            Assert.AreEqual("llm_structured", proposal.GenerationMode);
            Assert.IsFalse(proposal.IsApprovedForApply);
            Assert.IsTrue(proposal.ValidationReport.Issues.Exists(i => i.Code == "INVALID_LLM_JSON"));
        }
    }
}
