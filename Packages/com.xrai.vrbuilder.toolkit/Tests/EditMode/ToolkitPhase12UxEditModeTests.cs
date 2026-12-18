using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using XRAI.Toolkit.VRBuilder.Editor.VisualStudio;

namespace XRAI.Toolkit.Tests.EditMode
{
    public class ToolkitPhase12UxEditModeTests
    {
        [TestCase(WelcomePresetKind.AiChatAssistant)]
        [TestCase(WelcomePresetKind.KnowledgeAssistant)]
        [TestCase(WelcomePresetKind.ContextAwareAi)]
        [TestCase(WelcomePresetKind.AiGuidedTraining)]
        [TestCase(WelcomePresetKind.VoiceAssistant)]
        public void WelcomePresets_HaveZeroOverlappingNodes_AndCompileCleanly(WelcomePresetKind kind)
        {
            WorkflowGraph g = WorkflowStudioUxHelpers.CreatePreset(kind);
            Assert.IsTrue(WorkflowValidator.Validate(g).IsValid, $"Preset {kind} failed validation.");

            // Verify pairwise non-overlapping bounding boxes (280x160)
            for (int i = 0; i < g.Nodes.Count; i++)
            {
                var rA = new Rect(g.Nodes[i].PositionX, g.Nodes[i].PositionY, WorkflowStudioUxHelpers.DefaultNodeWidth, WorkflowStudioUxHelpers.DefaultNodeHeight);
                for (int j = i + 1; j < g.Nodes.Count; j++)
                {
                    var rB = new Rect(g.Nodes[j].PositionX, g.Nodes[j].PositionY, WorkflowStudioUxHelpers.DefaultNodeWidth, WorkflowStudioUxHelpers.DefaultNodeHeight);
                    Assert.IsFalse(rA.Overlaps(rB), $"Preset {kind} nodes '{g.Nodes[i].Title}' and '{g.Nodes[j].Title}' overlap.");
                }
            }

            WorkflowCompilationResult comp = WorkflowCompiler.Compile(g, saveToAssets: false);
            Assert.IsTrue(comp.Success, $"Preset {kind} compilation failed.");
        }

        [Test]
        public void CollisionFreePlacement_AvoidsOverlaps_WhenDroppingAtOccupiedCoordinates()
        {
            var g = new WorkflowGraph { ProcessName = "CollisionTest" };
            var gv = new VisualWorkflowGraphView();
            gv.LoadGraph(g);

            // Drop 6 nodes at the exact same desired position (100, 100)
            for (int i = 0; i < 6; i++)
            {
                gv.CreateNodeAt("ask_ai", new Vector2(100f, 100f));
            }
            Assert.AreEqual(6, g.Nodes.Count);

            for (int i = 0; i < g.Nodes.Count; i++)
            {
                var rA = new Rect(g.Nodes[i].PositionX, g.Nodes[i].PositionY, WorkflowStudioUxHelpers.DefaultNodeWidth, WorkflowStudioUxHelpers.DefaultNodeHeight);
                for (int j = i + 1; j < g.Nodes.Count; j++)
                {
                    var rB = new Rect(g.Nodes[j].PositionX, g.Nodes[j].PositionY, WorkflowStudioUxHelpers.DefaultNodeWidth, WorkflowStudioUxHelpers.DefaultNodeHeight);
                    Assert.IsFalse(rA.Overlaps(rB), $"Dropped nodes {i} and {j} overlapped.");
                }
            }

            gv.AutoArrange();
            gv.FitToView();
        }

        [Test]
        public void SimpleMode_HidesUnrelatedAndInternalFields_WhileAdvancedExposesThem()
        {
            HashSet<string> llmSimple = WorkflowStudioUxHelpers.GetVisibleFieldsForNode("ask_ai", advancedMode: false);
            Assert.IsTrue(llmSimple.Contains("ProviderMode"));
            Assert.IsTrue(llmSimple.Contains("Model"));
            Assert.IsTrue(llmSimple.Contains("SystemPrompt"));
            Assert.IsTrue(llmSimple.Contains("TestModel"));
            Assert.IsFalse(llmSimple.Contains("TargetObjectId"));
            Assert.IsFalse(llmSimple.Contains("ObservedStateKey"));
            Assert.IsFalse(llmSimple.Contains("ProposedActionId"));
            Assert.IsFalse(llmSimple.Contains("EndpointUrl"));
            Assert.IsFalse(llmSimple.Contains("SessionId"));

            HashSet<string> llmAdv = WorkflowStudioUxHelpers.GetVisibleFieldsForNode("ask_ai", advancedMode: true);
            Assert.IsTrue(llmAdv.Contains("EndpointUrl"));
            Assert.IsTrue(llmAdv.Contains("Temperature"));
            Assert.IsTrue(llmAdv.Contains("MaxTokens"));
            Assert.IsTrue(llmAdv.Contains("BearerEnvVarName"));
            Assert.IsTrue(llmAdv.Contains("SessionId"));

            HashSet<string> voiceSimple = WorkflowStudioUxHelpers.GetVisibleFieldsForNode("speak_response", advancedMode: false);
            Assert.IsTrue(voiceSimple.Contains("VoiceLanguage"));
            Assert.IsTrue(voiceSimple.Contains("BindAudioSource"));
            Assert.IsFalse(voiceSimple.Contains("TargetObjectId"));
            Assert.IsFalse(voiceSimple.Contains("ObservedStateKey"));
        }

        [Test]
        public void ConnectionSuggestions_AndStatusBadges_WorkAcrossNodes()
        {
            IReadOnlyList<string> afterStart = WorkflowStudioUxHelpers.GetSuggestedNextNodeTypes("user_question");
            Assert.Contains("ask_ai", (System.Collections.ICollection)afterStart);

            IReadOnlyList<string> afterAi = WorkflowStudioUxHelpers.GetSuggestedNextNodeTypes("ask_ai");
            Assert.Contains("display_answer", (System.Collections.ICollection)afterAi);

            var g = WorkflowStudioUxHelpers.CreatePreset(WelcomePresetKind.AiChatAssistant);
            NodeStatusInfo st = WorkflowStudioUxHelpers.GetNodeStatus(g.Nodes[0], g);
            Assert.IsTrue(st.IsConfigured);
            Assert.IsTrue(st.IsConnected);
        }
    }
}
