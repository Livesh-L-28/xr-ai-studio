using System.Linq;
using UnityEditor;
using UnityEngine;
using VRBuilder.Core;
using VRBuilder.Core.Configuration;
using VRBuilder.Core.Editor.ProcessAssets;
using XRAI.Toolkit.Studio.Editor;

namespace XRAI.Toolkit.VRBuilder.Editor.Workflows
{
    /// <summary>
    /// Registers the VR Builder process generator hook into com.xrai.toolkit.core
    /// without coupling the core package to VR Builder.
    /// </summary>
    [InitializeOnLoad]
    public static class VrTrainingProcessHookRegistrar
    {
        static VrTrainingProcessHookRegistrar()
        {
            AiApplicationStore.VrBuilderProcessGeneratorHook = GenerateVrBuilderProcess;
        }

        public static string GenerateVrBuilderProcess(AiApplicationDefinition app)
        {
            if (app == null) return string.Empty;
            string procName = string.IsNullOrWhiteSpace(app.TrainingProcedureName) ? "XRAI_Training_Process" : app.TrainingProcedureName.Trim();

            var cfg = new WorkflowTemplateConfig
            {
                ProcessName = procName,
                Domain = app.Name,
                KnowledgeBaseId = string.IsNullOrWhiteSpace(app.KnowledgeBaseId) ? "kb-training" : app.KnowledgeBaseId,
                TargetObjectId = app.AllowedTargetObjects.FirstOrDefault() ?? "training_object",
                ProposedActionId = app.AllowedActions.FirstOrDefault() ?? "close_panel",
                ObservedStateKey = string.IsNullOrWhiteSpace(app.ExpectedObservedStateKey) ? "panel_closed" : app.ExpectedObservedStateKey,
                ObservedStateExpectedValue = string.IsNullOrWhiteSpace(app.ExpectedObservedStateValue) ? "true" : app.ExpectedObservedStateValue
            };

            IProcess proc = WorkflowTemplateFactory.CreateProcess(WorkflowTemplateKind.AiGuidedProcedure, cfg);
            ProcessAssetManager.Save(proc);

            RuntimeConfigurator configurator = Object.FindFirstObjectByType<RuntimeConfigurator>();
            if (configurator == null)
            {
                var rcGo = new GameObject("PROCESS_CONFIGURATION");
                Undo.RegisterCreatedObjectUndo(rcGo, "Create VR Builder RuntimeConfigurator");
                configurator = rcGo.AddComponent<RuntimeConfigurator>();
            }
            configurator.SetSelectedProcess(ProcessAssetUtils.GetProcessAssetPath(proc.Data.Name));
            EditorUtility.SetDirty(configurator);
            AssetDatabase.Refresh();
            return proc.Data.Name;
        }
    }
}
