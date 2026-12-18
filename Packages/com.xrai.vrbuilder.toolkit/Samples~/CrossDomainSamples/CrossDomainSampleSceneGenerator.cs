#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace XRAI.Toolkit.Samples
{
    /// <summary>
    /// Reproducible scene generator for the Generic Equipment and Generic Printer public samples.
    /// </summary>
    public static class CrossDomainSampleSceneGenerator
    {
        public const string DefaultOutputFolder = "Assets/XRAI_SampleScenes";

        [MenuItem("XR AI Toolkit/Samples/Generate Public Sample Scenes")]
        public static void GenerateAllSampleScenes()
        {
            GenerateEquipmentScene(Path.Combine(DefaultOutputFolder, "GenericEquipmentSample.unity"));
            GeneratePrinterScene(Path.Combine(DefaultOutputFolder, "GenericPrinterSample.unity"));
            GenerateInteractiveEquipmentScene(Path.Combine(DefaultOutputFolder, "InteractiveEquipmentDemo.unity"));
            GenerateInteractivePrinterScene(Path.Combine(DefaultOutputFolder, "InteractivePrinterDemo.unity"));
            AssetDatabase.Refresh();
        }

        public static string GenerateEquipmentScene(string scenePath)
        {
            return GenerateScene<GenericEquipmentSampleSetup>("GenericEquipmentSample", scenePath);
        }

        public static string GeneratePrinterScene(string scenePath)
        {
            return GenerateScene<GenericPrinterSampleSetup>("GenericPrinterSample", scenePath);
        }

        public static string GenerateInteractiveEquipmentScene(string scenePath)
        {
            return GenerateScene<InteractiveEquipmentDemo>("InteractiveEquipmentDemo", scenePath, setAutoRun: false);
        }

        public static string GenerateInteractivePrinterScene(string scenePath)
        {
            return GenerateScene<InteractivePrinterDemo>("InteractivePrinterDemo", scenePath, setAutoRun: false);
        }

        private static string GenerateScene<TSetup>(string rootName, string scenePath, bool setAutoRun = true) where TSetup : MonoBehaviour
        {
            string dir = Path.GetDirectoryName(scenePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var go = new GameObject(rootName);
            TSetup setup = go.AddComponent<TSetup>();
            if (setAutoRun)
            {
                SerializedObject so = new SerializedObject(setup);
                SerializedProperty autoRunProp = so.FindProperty("autoRunOnStart");
                if (autoRunProp != null)
                {
                    autoRunProp.boolValue = true;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
            }

            EditorSceneManager.SaveScene(scene, scenePath);
            return scenePath;
        }
    }
}
#endif
