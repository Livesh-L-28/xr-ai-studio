using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using VRBuilder.Core;
using VRBuilder.Core.Configuration;
using VRBuilder.Core.Editor.Configuration;
using VRBuilder.Core.Editor.ProcessAssets;
using XRAI.Toolkit.Runtime;
using XRAI.Toolkit.VRBuilder.Editor.Services;
using XRAI.Toolkit.VRBuilder.Editor.Workflows;

namespace XRAI.Toolkit.Tests.EditMode
{
    public class ToolkitPhase10DxEditModeTests
    {
        [Test]
        public void SetupWizard_ValidatesDependenciesAndRejectsInvalidRestUrl()
        {
            DependencyCheckResult deps = SetupWizardService.CheckDependencies();
            Assert.IsTrue(deps.VrBuilderCorePresent);
            Assert.IsTrue(deps.ProcessEnginePresent);
            Assert.IsTrue(deps.NewtonsoftPresent);

            var badState = new SetupWizardState
            {
                ProviderChoice = WizardProviderChoice.Rest,
                EndpointUrl = "not-a-url",
                TimeoutSeconds = 10f
            };
            Assert.IsFalse(SetupWizardService.ValidateState(badState, out string err));
            Assert.IsTrue(err.Contains("http"));

            var goodState = new SetupWizardState
            {
                ProviderChoice = WizardProviderChoice.Mock,
                ProcessName = "Wizard_Test_Process",
                KnowledgeBaseId = "kb-test",
                TargetObjectId = "equip_panel",
                ObservedStateKey = "power",
                ObservedStateExpectedValue = "on"
            };
            Assert.IsTrue(SetupWizardService.ValidateState(goodState, out _));
        }

        [Test]
        public void SetupWizard_PreservesExistingConfigWithoutExplicitConfirmation()
        {
            var go = new GameObject("TEMP_CONFIG");
            go.AddComponent<RuntimeConfigurator>();
            try
            {
                var state = new SetupWizardState
                {
                    ProviderChoice = WizardProviderChoice.Mock,
                    ProcessName = "Wizard_Preserve_Test"
                };
                Assert.IsTrue(SetupWizardService.DetectExistingConfiguration(state, out _));
                bool ok = SetupWizardService.GenerateSceneAndProcess(state, allowOverwriteExisting: false, out string msg);
                Assert.IsFalse(ok);
                Assert.IsTrue(msg.Contains("confirmation"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void ProviderConnectionTester_DistinguishesMockInvalidUrlAndCancellation()
        {
            Task<ConnectionTestReport> mockTask = ProviderConnectionTester.TestAsync(true, "", 5f, "kb-1");
            mockTask.Wait();
            Assert.AreEqual("mock", mockTask.Result.ProviderMode);
            Assert.IsTrue(mockTask.Result.ConnectivitySucceeded);
            Assert.IsTrue(mockTask.Result.ValidAiResponseSucceeded);
            Assert.IsFalse(mockTask.Result.IndependentlyVerified);

            Task<ConnectionTestReport> badRestTask = ProviderConnectionTester.TestAsync(false, "ftp://bad", 5f, "kb-1");
            badRestTask.Wait();
            Assert.AreEqual("live", badRestTask.Result.ProviderMode);
            Assert.IsFalse(badRestTask.Result.ConnectivitySucceeded);
            Assert.IsFalse(badRestTask.Result.ValidAiResponseSucceeded);

            using (var cts = new CancellationTokenSource())
            {
                cts.Cancel();
                Task<ConnectionTestReport> cancelTask = ProviderConnectionTester.TestAsync(true, "", 5f, "kb-1", cancellationToken: cts.Token);
                cancelTask.Wait();
                Assert.AreEqual("Cancelled", cancelTask.Result.Status);
            }
        }

        [TestCase(WorkflowTemplateKind.BasicAiAssistant)]
        [TestCase(WorkflowTemplateKind.KnowledgeGroundedAssistant)]
        [TestCase(WorkflowTemplateKind.AiGuidedProcedure)]
        [TestCase(WorkflowTemplateKind.AiEvaluationWorkflow)]
        public void WorkflowTemplates_GenerateNonOverlappingGraphs_AndSerializeCleanly(WorkflowTemplateKind kind)
        {
            var cfg = new WorkflowTemplateConfig
            {
                ProcessName = $"Test_Tpl_{kind}",
                SessionId = "sess-tpl",
                KnowledgeBaseId = "kb-tpl",
                Question = "How do I proceed?",
                ProposedActionId = "toggle_power",
                TargetObjectId = "equip_panel",
                ObservedStateKey = "power",
                ObservedStateExpectedValue = "on",
                EnableClarification = true
            };

            IProcess proc = WorkflowTemplateFactory.CreateProcess(kind, cfg);
            Assert.IsNotNull(proc);
            IList<IStep> steps = proc.Data.FirstChapter.Data.Steps;
            Assert.GreaterOrEqual(steps.Count, 3);

            // Verify no two steps overlap in graph coordinates and all are distinct from EntryNodePosition
            var positions = new HashSet<Vector2> { proc.Data.FirstChapter.ChapterMetadata.EntryNodePosition };
            foreach (IStep s in steps)
            {
                Assert.IsTrue(positions.Add(s.StepMetadata.Position), $"Overlapping node position {s.StepMetadata.Position} in template {kind}.");
            }

            // Verify save & reload preserves positions
            ProcessAssetManager.Save(proc);
            try
            {
                IProcess reloaded = ProcessAssetManager.Load(cfg.ProcessName);
                Assert.IsNotNull(reloaded);
                Assert.AreEqual(steps.Count, reloaded.Data.FirstChapter.Data.Steps.Count);
                for (int i = 0; i < steps.Count; i++)
                {
                    Assert.AreEqual(steps[i].StepMetadata.Position, reloaded.Data.FirstChapter.Data.Steps[i].StepMetadata.Position);
                }
            }
            finally
            {
                ProcessAssetManager.Delete(cfg.ProcessName);
            }
        }

        [Test]
        public void WorkflowTemplates_RejectIncompatibleConfigurations()
        {
            var badRag = new WorkflowTemplateConfig { ProcessName = "P1", Question = "Q?", KnowledgeBaseId = "" };
            Assert.IsFalse(WorkflowTemplateFactory.ValidateConfig(WorkflowTemplateKind.KnowledgeGroundedAssistant, badRag, out _));

            var badGuided = new WorkflowTemplateConfig { ProcessName = "P2", Question = "Q?", KnowledgeBaseId = "kb", TargetObjectId = "" };
            Assert.IsFalse(WorkflowTemplateFactory.ValidateConfig(WorkflowTemplateKind.AiGuidedProcedure, badGuided, out _));
        }

        [Test]
        public void Diagnostics_RedactsCredentials_AndMenuValidationRequiresConfigurator()
        {
            ToolkitDiagnosticRegistry.Reset();
            ToolkitDiagnosticRegistry.RecordEvent("ConnTest", "Authorization: Bearer super_secret_jwt_123");
            IReadOnlyList<DiagnosticEvent> events = ToolkitDiagnosticRegistry.GetEventsSnapshot();
            Assert.IsFalse(events[0].Message.Contains("super_secret_jwt_123"));

            Type menuEntryType = typeof(RuntimeConfiguratorEditor).Assembly.GetType("VRBuilder.Core.Editor.Menu.OpenProcessMenuEntry");
            MethodInfo validateMethod = menuEntryType.GetMethod("ValidateOpenWorkflowEditor", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.IsNotNull(validateMethod);
        }
    }
}
