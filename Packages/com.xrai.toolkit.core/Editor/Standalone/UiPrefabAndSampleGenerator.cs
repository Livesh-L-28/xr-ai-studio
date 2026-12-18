using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using XRAI.Toolkit.Components;

namespace XRAI.Toolkit.Standalone.Editor
{
    /// <summary>
    /// Generates all 8 reusable UI prefabs bound to genuine runtime components
    /// and standalone example scenes (AI Chat & Intelligent NPC) without VR Builder.
    /// </summary>
    public static class UiPrefabAndSampleGenerator
    {
        public const string PrefabFolder = "Assets/XRAI_Prefabs";
        public const string SceneFolder = "Assets/XRAI_StandaloneScenes";

        [MenuItem("Tools/XR AI Toolkit/Generate Reusable UI Prefabs")]
        public static void GenerateAllPrefabs()
        {
            if (!Directory.Exists(PrefabFolder)) Directory.CreateDirectory(PrefabFolder);

            CreatePanelPrefab("AI_Chat_Panel.prefab", typeof(AiChatUiComponent), typeof(AiAssistantComponent));
            CreatePanelPrefab("Voice_Interaction_Panel.prefab", typeof(AiVoiceOutputComponent), typeof(AudioSource));
            CreatePanelPrefab("NPC_Dialogue_Panel.prefab", typeof(AiNpcControllerComponent), typeof(AiAssistantComponent), typeof(AiMemoryComponent));
            CreatePanelPrefab("Object_Information_Panel.prefab", typeof(AiObjectAssistantComponent), typeof(AiSceneObserverComponent));
            CreatePanelPrefab("Training_HUD.prefab", typeof(AiEvaluatorComponent), typeof(AiActionControllerComponent));
            CreatePanelPrefab("Citation_Viewer.prefab", typeof(AiKnowledgeAssistantComponent));
            CreatePanelPrefab("AI_Loading_Indicator.prefab");
            CreatePanelPrefab("Error_Notification_Panel.prefab", typeof(AiEventTriggerComponent));

            AssetDatabase.Refresh();
            Debug.Log($"[XRAI] Generated 8 reusable UI prefabs in '{PrefabFolder}'.");
        }

        [MenuItem("Tools/XR AI Toolkit/Generate Standalone AI & NPC Scenes")]
        public static void GenerateStandaloneSampleScenes()
        {
            if (!Directory.Exists(SceneFolder)) Directory.CreateDirectory(SceneFolder);

            // 1. Standalone AI Chat Scene
            Scene chatScene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var chatGo = new GameObject("StandaloneAiAssistant");
            chatGo.AddComponent<AiAssistantComponent>();
            chatGo.AddComponent<AiMemoryComponent>();
            chatGo.AddComponent<AiEvaluatorComponent>();
            EditorSceneManager.SaveScene(chatScene, Path.Combine(SceneFolder, "StandaloneAiChatSample.unity"));

            // 2. Intelligent NPC Scene
            Scene npcScene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "GuideNPC";
            body.transform.position = new Vector3(0f, 1f, 0f);
            body.AddComponent<AiAssistantComponent>();
            body.AddComponent<AiMemoryComponent>();
            body.AddComponent<AiActionControllerComponent>();
            body.AddComponent<AiNpcControllerComponent>();
            EditorSceneManager.SaveScene(npcScene, Path.Combine(SceneFolder, "IntelligentNpcSample.unity"));

            AssetDatabase.Refresh();
        }

        private static void CreatePanelPrefab(string fileName, params System.Type[] components)
        {
            var go = new GameObject(Path.GetFileNameWithoutExtension(fileName));
            var rect = go.AddComponent<RectTransform>();
            rect.sizeDelta = new Vector2(420f, 260f);
            go.AddComponent<CanvasRenderer>();
            var img = go.AddComponent<Image>();
            img.color = new Color(0.12f, 0.14f, 0.18f, 0.92f);

            var textGo = new GameObject("Label");
            textGo.transform.SetParent(go.transform, false);
            var t = textGo.AddComponent<Text>();
            t.text = go.name.Replace('_', ' ');
            t.color = Color.white;
            t.alignment = TextAnchor.MiddleCenter;

            if (components != null)
            {
                foreach (System.Type c in components)
                {
                    if (c != null && go.GetComponent(c) == null) go.AddComponent(c);
                }
            }

            string path = Path.Combine(PrefabFolder, fileName);
            PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
        }
    }
}
