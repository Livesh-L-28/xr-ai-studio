using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor.Experimental.GraphView;
using UnityEngine;
using VRBuilder.Core;
using VRBuilder.Core.Editor.ProcessAssets;
using XRAI.Toolkit.VRBuilder.Editor.VisualStudio;

namespace XRAI.Toolkit.Tests.EditMode
{
    public class ToolkitPhase11VisualStudioEditModeTests
    {
        [Test]
        public void NodeRegistry_ExposesAll18FunctionalNodes_AndSupportsSearch()
        {
            Assert.AreEqual(18, NodeRegistry.All.Count);
            Assert.IsTrue(NodeRegistry.Search("Grounded").Any(d => d.TypeId == "grounded_guidance"));
            Assert.IsTrue(NodeRegistry.Search("Observed").Any(d => d.TypeId == "verify_observed_state"));
        }

        [Test]
        public void WorkflowValidator_RejectsInvalidGraphs_AndAllowsControlledClarificationLoop()
        {
            // Disconnected node & missing AI node
            var gBad = new WorkflowGraph { ProcessName = "BadProc" };
            var nStart = new WorkflowNode { NodeType = "user_question", Title = "Start" };
            var nDisc = new WorkflowNode { NodeType = "display_answer", Title = "Orphan" };
            gBad.Nodes.AddRange(new[] { nStart, nDisc });
            WorkflowValidationReport rBad = WorkflowValidator.Validate(gBad);
            Assert.IsFalse(rBad.IsValid);
            Assert.IsTrue(rBad.Errors.Any(e => e.Contains("Disconnected")));

            // Failure -> Procedure Completion blocked
            var gUnsafe = new WorkflowGraph { ProcessName = "UnsafeProc" };
            var uStart = new WorkflowNode { NodeType = "user_question", Title = "Start" };
            var uAi = new WorkflowNode { NodeType = "ask_ai", Title = "Ask" };
            var uDone = new WorkflowNode { NodeType = "procedure_complete", Title = "Done" };
            gUnsafe.Nodes.AddRange(new[] { uStart, uAi, uDone });
            gUnsafe.Edges.Add(new WorkflowEdge { FromNodeId = uStart.NodeId, FromPortId = "out", ToNodeId = uAi.NodeId, ToPortId = "in" });
            gUnsafe.Edges.Add(new WorkflowEdge { FromNodeId = uAi.NodeId, FromPortId = "failure", ToNodeId = uDone.NodeId, ToPortId = "in" });
            WorkflowValidationReport rUnsafe = WorkflowValidator.Validate(gUnsafe);
            Assert.IsFalse(rUnsafe.IsValid);
            Assert.IsTrue(rUnsafe.Errors.Any(e => e.Contains("Failure route")));

            // Controlled clarification loop in Template A is valid
            WorkflowGraph gClar = VisualWorkflowTemplates.CreateTemplate(VisualTemplateKind.BasicAiAssistant);
            Assert.IsTrue(WorkflowValidator.Validate(gClar).IsValid);
        }

        [TestCase(VisualTemplateKind.BasicAiAssistant)]
        [TestCase(VisualTemplateKind.KnowledgeGroundedAssistant)]
        [TestCase(VisualTemplateKind.ContextAwareAssistant)]
        [TestCase(VisualTemplateKind.AiGuidedProcedureWithEvaluation)]
        public void WorkflowCompiler_DeterministicallyCompilesTemplates_WithoutDuplicateExitTransitions(VisualTemplateKind kind)
        {
            WorkflowGraph graph = VisualWorkflowTemplates.CreateTemplate(kind);
            WorkflowCompilationResult res1 = WorkflowCompiler.Compile(graph, saveToAssets: false);
            WorkflowCompilationResult res2 = WorkflowCompiler.Compile(graph, saveToAssets: false);

            Assert.IsTrue(res1.Success);
            Assert.IsTrue(res2.Success);
            Assert.AreEqual(res1.Process.Data.FirstChapter.Data.Steps.Count, res2.Process.Data.FirstChapter.Data.Steps.Count);

            // Verify zero duplicate "Go to next Chapter" (TargetStep == null) transitions on any step
            foreach (IStep step in res1.Process.Data.FirstChapter.Data.Steps)
            {
                int nullTransitions = step.Data.Transitions.Data.Transitions.Count(t => t.Data.TargetStep == null);
                Assert.LessOrEqual(nullTransitions, 1, $"Step '{step.Data.Name}' has duplicate exit transitions.");
            }

            // Verify non-overlapping positions
            var posSet = new HashSet<Vector2> { res1.Process.Data.FirstChapter.ChapterMetadata.EntryNodePosition };
            foreach (IStep step in res1.Process.Data.FirstChapter.Data.Steps)
            {
                Assert.IsTrue(posSet.Add(step.StepMetadata.Position), $"Overlapping position on step '{step.Data.Name}'.");
            }
        }

        [Test]
        public void WorkflowCompiler_ProtectsExistingProcess_AndRoundTripsSerialization()
        {
            WorkflowGraph equip = VisualWorkflowTemplates.CreateEquipmentSampleWorkflow();
            equip.ProcessName = "Test_Visual_Overwrite_Guard";
            string json = equip.ToJson();
            WorkflowGraph reloaded = WorkflowGraph.FromJson(json);
            Assert.AreEqual(equip.Nodes.Count, reloaded.Nodes.Count);
            Assert.AreEqual(equip.Edges.Count, reloaded.Edges.Count);

            WorkflowCompilationResult first = WorkflowCompiler.Compile(reloaded, saveToAssets: true, allowOverwrite: true);
            Assert.IsTrue(first.Success);
            try
            {
                WorkflowCompilationResult blocked = WorkflowCompiler.Compile(reloaded, saveToAssets: true, allowOverwrite: false);
                Assert.IsFalse(blocked.Success);
                Assert.IsTrue(blocked.Errors.Any(e => e.Contains("confirmation")));
            }
            finally
            {
                ProcessAssetManager.Delete("Test_Visual_Overwrite_Guard");
            }
        }

        [Test]
        public void VisualWorkflowGraphView_SupportsNodeCreationAutoArrangeAndSampleWorkflows()
        {
            var gv = new VisualWorkflowGraphView();
            WorkflowGraph equip = VisualWorkflowTemplates.CreateEquipmentSampleWorkflow();
            WorkflowGraph printer = VisualWorkflowTemplates.CreatePrinterSampleWorkflow();
            gv.LoadGraph(equip);
            gv.CreateNodeAt("display_answer", new Vector2(500, 400));
            gv.AutoArrange();

            Assert.IsTrue(WorkflowValidator.Validate(printer).IsValid);
            WorkflowCompilationResult pRes = WorkflowCompiler.Compile(printer, saveToAssets: false);
            Assert.IsTrue(pRes.Success);
        }
    }
}
