using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using VRBuilder.Core;
using VRBuilder.Core.Configuration;
using VRBuilder.Core.Editor.ProcessAssets;

namespace XRAI.Toolkit.Samples.Editor
{
    /// <summary>
    /// Generates an editor-ready demonstration scene with official VR Builder RuntimeConfigurator
    /// and saved editable processes in Assets/StreamingAssets/Processes/ so Window > VR Builder > Process Editor is enabled.
    /// </summary>
    public static class CrossDomainSampleAuthoringGenerator
    {
        public const string AuthoringDemoScenePath = "Assets/XRAI_SampleScenes/GenericEquipmentAuthoringDemo.unity";

        [MenuItem("XR AI Toolkit/Samples/Generate Editor-Ready Authoring Demo")]
        public static void GenerateAuthoringDemoScene()
        {
            string dir = Path.GetDirectoryName(AuthoringDemoScenePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            // Create/open clean scene with official VR Builder PROCESS_CONFIGURATION (RuntimeConfigurator)
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            var configGo = new GameObject("PROCESS_CONFIGURATION");
            RuntimeConfigurator configurator = configGo.AddComponent<RuntimeConfigurator>();

            var equipGo = new GameObject("GenericEquipmentSample");
            GenericEquipmentSampleSetup equipSetup = equipGo.AddComponent<GenericEquipmentSampleSetup>();
            IProcess equipProc = equipSetup.BuildSampleProcess();
            ProcessAssetManager.Save(equipProc);

            var printerTempGo = new GameObject("GenericPrinterTemp");
            GenericPrinterSampleSetup printerSetup = printerTempGo.AddComponent<GenericPrinterSampleSetup>();
            IProcess printerProc = printerSetup.BuildSampleProcess();
            ProcessAssetManager.Save(printerProc);
            Object.DestroyImmediate(printerTempGo);

            SerializedObject equipSo = new SerializedObject(equipSetup);
            SerializedProperty autoRunProp = equipSo.FindProperty("autoRunOnStart");
            if (autoRunProp != null)
            {
                autoRunProp.boolValue = true;
                equipSo.ApplyModifiedPropertiesWithoutUndo();
            }

            configurator.SetSelectedProcess(ProcessAssetUtils.GetProcessAssetPath(equipProc.Data.Name));
            EditorUtility.SetDirty(configurator);
            EditorSceneManager.SaveScene(scene, AuthoringDemoScenePath);
            ExportSampleVisualWorkflows();
            AssetDatabase.Refresh();
            Debug.Log($"[XRAI_AUTHORING_DEMO] Saved scene '{AuthoringDemoScenePath}' with process '{equipProc.Data.Name}' and '{printerProc.Data.Name}'.");
        }

        [MenuItem("XR AI Toolkit/Samples/Generate Visual Workflow Sample Assets")]
        public static void ExportSampleVisualWorkflows()
        {
            string wfDir = "Assets/XRAI_SampleWorkflows";
            if (!Directory.Exists(wfDir)) Directory.CreateDirectory(wfDir);
            File.WriteAllText(Path.Combine(wfDir, "GenericEquipmentWorkflow.xraiworkflow.json"),
                XRAI.Toolkit.VRBuilder.Editor.VisualStudio.VisualWorkflowTemplates.CreateEquipmentSampleWorkflow().ToJson());
            File.WriteAllText(Path.Combine(wfDir, "GenericPrinterWorkflow.xraiworkflow.json"),
                XRAI.Toolkit.VRBuilder.Editor.VisualStudio.VisualWorkflowTemplates.CreatePrinterSampleWorkflow().ToJson());
            AssetDatabase.Refresh();
        }
    }
}
