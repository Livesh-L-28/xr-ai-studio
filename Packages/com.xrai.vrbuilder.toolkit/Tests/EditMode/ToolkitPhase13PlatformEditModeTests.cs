using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.VRBuilder.Editor.Profiles;
using XRAI.Toolkit.VRBuilder.Editor.VisualStudio;

namespace XRAI.Toolkit.Tests.EditMode
{
    public class ToolkitPhase13PlatformEditModeTests
    {
        [Test]
        public void ProfileStore_CreateDuplicateSaveReload_AndReferenceProtection()
        {
            string tempPath = Path.Combine(Path.GetTempPath(), $"xrai_profiles_{System.Guid.NewGuid():N}.json");
            try
            {
                ToolkitProfileBundle bundle = ToolkitProfileStore.CreateDefaultBundle();
                LlmProfile copy = ToolkitProfileStore.DuplicateLlmProfile(bundle, bundle.LlmProfiles[1]);
                Assert.AreEqual(3, bundle.LlmProfiles.Count);

                ToolkitProfileStore.Save(bundle, tempPath);
                string json = File.ReadAllText(tempPath);
                Assert.IsFalse(json.Contains("sk-"), "No API secrets may be serialized.");

                ToolkitProfileBundle reloaded = ToolkitProfileStore.Load(tempPath);
                Assert.AreEqual(3, reloaded.LlmProfiles.Count);

                // Bind profile to a workflow node -> deletion must be blocked
                WorkflowGraph g = VisualWorkflowTemplates.CreateTemplate(VisualTemplateKind.BasicAiAssistant);
                WorkflowNode aiNode = g.Nodes.First(n => n.NodeType == "ask_ai");
                ToolkitProfileStore.ApplyLlmProfileToNode(copy, aiNode);

                Assert.IsFalse(ToolkitProfileStore.TryDeleteLlmProfile(reloaded, copy.ProfileId, g, out string err));
                Assert.IsTrue(err.Contains("referenced"));

                // Unbind -> deletion succeeds
                aiNode.LlmProfileId = string.Empty;
                Assert.IsTrue(ToolkitProfileStore.TryDeleteLlmProfile(reloaded, copy.ProfileId, g, out _));
            }
            finally
            {
                if (File.Exists(tempPath)) File.Delete(tempPath);
            }
        }

        [Test]
        public void KnowledgeProfile_ChunksPlainText_AndBuildsInMemoryProvider()
        {
            var kp = new KnowledgeProfile { KnowledgeBaseId = "kb-chunk-test" };
            kp.ManualEntries = ToolkitProfileStore.ChunkPlainText("doc-a", "Safety Manual", new string('A', 200) + " " + new string('B', 200), chunkSizeChars: 150);
            Assert.GreaterOrEqual(kp.ManualEntries.Count, 2);

            InMemoryKnowledgeProvider prov = ToolkitProfileStore.BuildKnowledgeProvider(kp);
            Assert.IsTrue(prov.SupportsDirectRetrieval);
        }

        [TestCase(VisualTemplateKind.BasicAiAssistant)]
        [TestCase(VisualTemplateKind.KnowledgeGroundedAssistant)]
        [TestCase(VisualTemplateKind.ContextAwareAssistant)]
        [TestCase(VisualTemplateKind.AiGuidedProcedureWithEvaluation)]
        [TestCase(VisualTemplateKind.MultiTurnAssistant)]
        [TestCase(VisualTemplateKind.VoiceOutputAssistant)]
        public void AllSixTemplates_ValidateNonOverlapping_AndCompileCleanly(VisualTemplateKind kind)
        {
            WorkflowGraph g = VisualWorkflowTemplates.CreateTemplate(kind);
            Assert.IsTrue(WorkflowValidator.Validate(g).IsValid, $"Template {kind} failed validation.");

            WorkflowCompilationResult comp = WorkflowCompiler.Compile(g, saveToAssets: false);
            Assert.IsTrue(comp.Success, $"Template {kind} failed compilation.");
            Assert.GreaterOrEqual(comp.Process.Data.FirstChapter.Data.Steps.Count, 3);
        }
    }
}
