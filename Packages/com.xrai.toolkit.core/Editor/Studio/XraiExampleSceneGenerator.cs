using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using XRAI.Toolkit.Components;
using XRAI.Toolkit.Runtime.Providers;

namespace XRAI.Toolkit.Studio.Editor
{
    public static class XraiExampleSceneGenerator
    {
        public const string ExamplesFolder = "Assets/Examples";
        public const string ManualsFolder = "Assets/Examples/Manuals";

        [MenuItem("Tools/XR AI Toolkit/Examples/Generate All Three Example Scenes", priority = 40)]
        public static void GenerateBothExamples()
        {
            XraiPrefabFactory.EnsureAllPrefabsExist();
            GenerateEquipmentExample();
            GeneratePrinterExample();
            GenerateNpcExample();
            AssetDatabase.Refresh();
        }

        public static string GenerateEquipmentExample()
        {
            Directory.CreateDirectory(ManualsFolder);
            string manualPath = Path.Combine(ManualsFolder, "equipment_manual.txt");
            File.WriteAllText(manualPath,
                "Equipment Safety & Operation Manual\n" +
                "1. Power Button (power_btn): Press once to toggle main power ON or OFF.\n" +
                "2. Econo Power Button (econo_btn): Reduces peak current draw by 20% during steady operation.\n" +
                "3. Temperature Range: Safe operating range is 16C to 30C.\n" +
                "4. Maintenance: Always verify power is OFF before opening the filter cover.\n");

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            var unit = GameObject.CreatePrimitive(PrimitiveType.Cube);
            unit.name = "EquipmentUnit";
            unit.transform.position = new Vector3(0f, 1f, 3f);
            unit.transform.localScale = new Vector3(1.2f, 0.7f, 0.4f);

            var powerBtn = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            powerBtn.name = "power_btn";
            powerBtn.transform.SetParent(unit.transform);
            powerBtn.transform.localPosition = new Vector3(-0.35f, 0.1f, -0.6f);
            powerBtn.transform.localScale = Vector3.one * 0.2f;

            var econoBtn = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            econoBtn.name = "econo_btn";
            econoBtn.transform.SetParent(unit.transform);
            econoBtn.transform.localPosition = new Vector3(0.35f, 0.1f, -0.6f);
            econoBtn.transform.localScale = Vector3.one * 0.2f;

            var observer = unit.AddComponent<AiSceneObserverComponent>();
            observer.SetObservedValue("power", "on");
            observer.SetObservedValue("mode", "cool");
            observer.SetObservedValue("temperature_c", "24");

            var highlighter = unit.AddComponent<AiObjectHighlighter>();
            highlighter.RegisterTarget("power_btn", powerBtn, "Main Power Toggle");
            highlighter.RegisterTarget("econo_btn", econoBtn, "Econo Power Mode");

            var actions = unit.AddComponent<AiActionControllerComponent>();

            GameObject chatPanel = XraiPrefabFactory.AddPrefabToActiveScene("ui_chat_panel");
            var assistant = chatPanel.GetComponent<AiAssistantComponent>();
            assistant.ConfigureProvider(LlmProviderKind.Ollama, "http://127.0.0.1:11434", "llama3.2:3b",
                "You are an Equipment Assistant. Ground answers in the manual and current equipment state.");
            var kb = chatPanel.AddComponent<AiKnowledgeAssistantComponent>();
            kb.Bind(assistant, "kb-equipment");
            AssetDatabase.ImportAsset(manualPath);
            kb.BindDocument(AssetDatabase.LoadAssetAtPath<TextAsset>(manualPath));

            string scenePath = Path.Combine(ExamplesFolder, "EquipmentAssistantDemo.unity");
            EditorSceneManager.SaveScene(scene, scenePath);
            return scenePath;
        }

        public static string GeneratePrinterExample()
        {
            Directory.CreateDirectory(ManualsFolder);
            string manualPath = Path.Combine(ManualsFolder, "printer_manual.txt");
            File.WriteAllText(manualPath,
                "Office Printer Maintenance Manual\n" +
                "1. Paper Tray (paper_tray): Holds up to 250 sheets of A4 paper.\n" +
                "2. Toner Door (toner_door): Open only when printer status is Ready or Idle.\n" +
                "3. Jam Recovery: Open toner_door, pull jammed sheet gently, then close door.\n");

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            var printer = GameObject.CreatePrimitive(PrimitiveType.Cube);
            printer.name = "OfficePrinter";
            printer.transform.position = new Vector3(0f, 0.9f, 3f);

            var tray = GameObject.CreatePrimitive(PrimitiveType.Cube);
            tray.name = "paper_tray";
            tray.transform.SetParent(printer.transform);
            tray.transform.localPosition = new Vector3(0f, -0.35f, -0.55f);
            tray.transform.localScale = new Vector3(0.7f, 0.2f, 0.3f);

            var tonerDoor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            tonerDoor.name = "toner_door";
            tonerDoor.transform.SetParent(printer.transform);
            tonerDoor.transform.localPosition = new Vector3(0f, 0.2f, -0.55f);
            tonerDoor.transform.localScale = new Vector3(0.7f, 0.35f, 0.1f);

            var observer = printer.AddComponent<AiSceneObserverComponent>();
            observer.SetObservedValue("printer_status", "ready");
            observer.SetObservedValue("paper_count", "120");

            var highlighter = printer.AddComponent<AiObjectHighlighter>();
            highlighter.RegisterTarget("paper_tray", tray, "A4 Paper Tray");
            highlighter.RegisterTarget("toner_door", tonerDoor, "Front Toner Access Door");

            GameObject chatPanel = XraiPrefabFactory.AddPrefabToActiveScene("ui_chat_panel");
            var assistant = chatPanel.GetComponent<AiAssistantComponent>();
            assistant.ConfigureProvider(LlmProviderKind.Ollama, "http://127.0.0.1:11434", "llama3.2:3b",
                "You are an Office Printer Assistant. Ground answers in the printer manual and observed state.");
            var kb = chatPanel.AddComponent<AiKnowledgeAssistantComponent>();
            kb.Bind(assistant, "kb-printer");
            AssetDatabase.ImportAsset(manualPath);
            kb.BindDocument(AssetDatabase.LoadAssetAtPath<TextAsset>(manualPath));

            string scenePath = Path.Combine(ExamplesFolder, "PrinterAssistantDemo.unity");
            EditorSceneManager.SaveScene(scene, scenePath);
            return scenePath;
        }

        public static string GenerateNpcExample()
        {
            Directory.CreateDirectory(ManualsFolder);
            string manualPath = Path.Combine(ManualsFolder, "museum_guide_lore.txt");
            File.WriteAllText(manualPath,
                "Museum Exhibit Guide\n" +
                "1. Solar Rover Exhibit: Launched in 2024 with autonomous terrain navigation.\n" +
                "2. Visitor Hours: Open 9:00 AM to 6:00 PM daily.\n");

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            var npcBody = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            npcBody.name = "GuideNPC";
            npcBody.transform.position = new Vector3(0f, 1f, 3f);

            var observer = npcBody.AddComponent<AiSceneObserverComponent>();
            observer.SetObservedValue("exhibit_zone", "Solar Rover Hall");

            GameObject chatPanel = XraiPrefabFactory.AddPrefabToActiveScene("ui_chat_panel");
            var assistant = chatPanel.GetComponent<AiAssistantComponent>();
            assistant.ConfigureProvider(LlmProviderKind.Ollama, "http://127.0.0.1:11434", "llama3.2:3b",
                "You are a friendly Museum Guide NPC. Answer using the exhibit guide.");
            var mem = chatPanel.GetComponent<AiMemoryComponent>();
            var npc = npcBody.AddComponent<AiNpcControllerComponent>();
            npc.Bind(assistant, mem, null, null);
            var kb = chatPanel.AddComponent<AiKnowledgeAssistantComponent>();
            kb.Bind(assistant, "kb-museum");
            AssetDatabase.ImportAsset(manualPath);
            kb.BindDocument(AssetDatabase.LoadAssetAtPath<TextAsset>(manualPath));

            string scenePath = Path.Combine(ExamplesFolder, "NpcAssistantDemo.unity");
            EditorSceneManager.SaveScene(scene, scenePath);
            return scenePath;
        }

        public static void BuildStandaloneExamplePlayer()
        {
            GenerateBothExamples();
            string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Builds/Win64"));
            Directory.CreateDirectory(outDir);
            string exePath = Path.Combine(outDir, "XRAI_Studio_Examples.exe");
            var report = BuildPipeline.BuildPlayer(
                new[]
                {
                    "Assets/Examples/EquipmentAssistantDemo.unity",
                    "Assets/Examples/PrinterAssistantDemo.unity"
                },
                exePath,
                BuildTarget.StandaloneWindows64,
                BuildOptions.None);
            Debug.Log($"[XRAI] Win64 Build Result={report.summary.result} Errors={report.summary.totalErrors} Warnings={report.summary.totalWarnings} SizeBytes={report.summary.totalSize}");
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
            {
                EditorApplication.Exit(1);
            }
        }

        public static void BuildAndroidArm64Il2CppTest()
        {
            GenerateBothExamples();
            PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Builds/Android"));
            Directory.CreateDirectory(outDir);
            string apkPath = Path.Combine(outDir, "XRAI_Studio_QuestTest.apk");
            var report = BuildPipeline.BuildPlayer(
                new[] { "Assets/Examples/EquipmentAssistantDemo.unity" },
                apkPath,
                BuildTarget.Android,
                BuildOptions.None);
            Debug.Log($"[XRAI] Android ARM64 IL2CPP Build Result={report.summary.result} Errors={report.summary.totalErrors} Warnings={report.summary.totalWarnings} SizeBytes={report.summary.totalSize}");
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
            {
                EditorApplication.Exit(1);
            }
        }
    }
}
