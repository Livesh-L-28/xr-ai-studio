using UnityEditor;
using UnityEngine;
using XRAI.Toolkit.Components;

namespace XRAI.Toolkit.Studio.Editor
{
    /// <summary>
    /// Stage 5: Direct Unity Hierarchy right-click menus and simplified Custom Inspectors.
    /// </summary>
    public static class XraiUnityMenusAndInspectors
    {
        [MenuItem("GameObject/XR AI/AI Chatbot", false, 10)]
        public static void CreateAiChatbot(MenuCommand cmd) => CreateQuickTemplate(ApplicationTemplateKind.AiChatbot, cmd);

        [MenuItem("GameObject/XR AI/Document Assistant", false, 11)]
        public static void CreateDocumentAssistant(MenuCommand cmd) => CreateQuickTemplate(ApplicationTemplateKind.DocumentAssistant, cmd);

        [MenuItem("GameObject/XR AI/Context-Aware Object", false, 12)]
        public static void CreateContextAwareObject(MenuCommand cmd) => CreateQuickTemplate(ApplicationTemplateKind.ContextAwareAssistant, cmd);

        [MenuItem("GameObject/XR AI/Intelligent NPC", false, 13)]
        public static void CreateIntelligentNpc(MenuCommand cmd) => CreateQuickTemplate(ApplicationTemplateKind.IntelligentNpc, cmd);

        [MenuItem("GameObject/XR AI/Voice Assistant", false, 14)]
        public static void CreateVoiceAssistant(MenuCommand cmd) => CreateQuickTemplate(ApplicationTemplateKind.VoiceAssistant, cmd);

        private static void CreateQuickTemplate(ApplicationTemplateKind kind, MenuCommand cmd)
        {
            AiApplicationBundle bundle = AiApplicationStore.Load();
            AiApplicationDefinition app = AiApplicationStore.CreateFromTemplate(kind, existingBundle: bundle);
            GameObject go = AiApplicationGenerator.GenerateIntoActiveScene(app, bundle);
            GameObjectUtility.SetParentAndAlign(go, cmd?.context as GameObject);
        }
    }

    [CustomEditor(typeof(AiAssistantComponent))]
    public sealed class AiAssistantComponentInspector : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            var comp = (AiAssistantComponent)target;
            EditorGUILayout.HelpBox($"XR AI Assistant • Busy={comp.IsBusy} • LastError={(string.IsNullOrEmpty(comp.LastError) ? "None" : comp.LastError)}", MessageType.Info);
            if (GUILayout.Button("Open XR AI Studio", GUILayout.Height(26)))
            {
                XraiStudioWindow.ShowStudio();
            }
            EditorGUILayout.Space(4);
            DrawDefaultInspector();
        }
    }

    [CustomEditor(typeof(AiNpcControllerComponent))]
    public sealed class AiNpcControllerComponentInspector : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            var comp = (AiNpcControllerComponent)target;
            bool missingAssist = serializedObject.FindProperty("assistant").objectReferenceValue == null;
            EditorGUILayout.HelpBox(missingAssist
                ? "Missing AiAssistantComponent reference! Click 'Fix Missing References' below."
                : "Intelligent NPC Ready — Preserves your configured AI Provider (Ollama / OpenAI / REST / Mock).",
                missingAssist ? MessageType.Warning : MessageType.Info);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Open XR AI Studio", GUILayout.Height(26)))
            {
                XraiStudioWindow.ShowStudio();
            }
            if (missingAssist && GUILayout.Button("Fix Missing References", GUILayout.Height(26)))
            {
                AiAssistantComponent a = comp.GetComponent<AiAssistantComponent>() ?? Undo.AddComponent<AiAssistantComponent>(comp.gameObject);
                serializedObject.FindProperty("assistant").objectReferenceValue = a;
                serializedObject.ApplyModifiedProperties();
            }
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.Space(4);
            DrawDefaultInspector();
        }
    }
}
