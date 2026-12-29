using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Events;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using XRAI.Toolkit.Components;
using XRAI.Toolkit.Runtime.Providers;

namespace XRAI.Toolkit.Studio.Editor
{
    public sealed class GenerationPreviewReport
    {
        public string GameObjectName;
        public string ExistingObjectAction;
        public List<string> ComponentsToAttach = new List<string>();
        public List<string> CreatedUiOrAssets = new List<string>();
        public List<string> WiredBindings = new List<string>();
        public string SessionId;
        public string ProviderSummary;
        public bool HasConflict;
        public string ConflictMessage;
    }

    /// <summary>
    /// Stage 3 & 4: Deterministic, Undo-aware Unity scene & application generator
    /// with full SerializedObject component wiring and UI Canvas/EventSystem creation.
    /// </summary>
    public static class AiApplicationGenerator
    {
        public static GenerationPreviewReport PreviewGeneration(AiApplicationDefinition app)
        {
            string targetName = string.IsNullOrWhiteSpace(app.BoundGameObjectName)
                ? SanitizeGoName(app.Name)
                : app.BoundGameObjectName;

            GameObject existing = GameObject.Find(targetName);
            var report = new GenerationPreviewReport
            {
                GameObjectName = targetName,
                SessionId = app.SessionId,
                ProviderSummary = $"{app.ProviderKind} / {(app.ProviderKind == LlmProviderKind.Mock ? "mock" : app.Model)}",
                HasConflict = existing != null,
                ConflictMessage = existing != null
                    ? $"GameObject '{targetName}' already exists in the active scene. Generation will update its AI components (with Undo) instead of creating a duplicate."
                    : string.Empty,
                ExistingObjectAction = existing != null ? "Update existing GameObject (Undo supported)" : "Create new GameObject in active scene"
            };

            report.ComponentsToAttach.Add(nameof(AiAssistantComponent));

            switch (app.Template)
            {
                case ApplicationTemplateKind.AiChatbot:
                    report.ComponentsToAttach.Add(nameof(AiMemoryComponent));
                    report.ComponentsToAttach.Add(nameof(AiChatUiComponent));
                    report.CreatedUiOrAssets.Add("XRAI_Canvas + EventSystem + Chat InputField / Send Button / Response Text");
                    report.WiredBindings.Add("AiChatUiComponent.assistant -> AiAssistantComponent");
                    report.WiredBindings.Add("SendButton.onClick -> AiChatUiComponent.SubmitQuestion");
                    break;
                case ApplicationTemplateKind.DocumentAssistant:
                    report.ComponentsToAttach.Add(nameof(AiKnowledgeAssistantComponent));
                    report.ComponentsToAttach.Add(nameof(AiChatUiComponent));
                    report.CreatedUiOrAssets.Add("XRAI_Canvas + Document Chat & Citation UI");
                    report.WiredBindings.Add("AiKnowledgeAssistantComponent.assistant -> AiAssistantComponent");
                    break;
                case ApplicationTemplateKind.ContextAwareAssistant:
                    report.ComponentsToAttach.Add(nameof(AiObjectAssistantComponent));
                    report.CreatedUiOrAssets.Add($"AiSceneObserverComponent on target '{(string.IsNullOrEmpty(app.ContextTargetObjectName) ? targetName : app.ContextTargetObjectName)}'");
                    report.WiredBindings.Add("AiObjectAssistantComponent.targetObserver -> AiSceneObserverComponent");
                    report.WiredBindings.Add("AiObjectAssistantComponent.assistant -> AiAssistantComponent");
                    break;
                case ApplicationTemplateKind.IntelligentNpc:
                    report.ComponentsToAttach.Add(nameof(AiMemoryComponent));
                    report.ComponentsToAttach.Add(nameof(AiActionControllerComponent));
                    report.ComponentsToAttach.Add(nameof(AiNpcControllerComponent));
                    report.CreatedUiOrAssets.Add("NPC Capsule (if no existing character) + NPC Dialogue UI");
                    report.WiredBindings.Add("AiNpcControllerComponent.assistant/memory/actionController/animator");
                    break;
                case ApplicationTemplateKind.VoiceAssistant:
                    report.ComponentsToAttach.Add(nameof(AudioSource));
                    report.ComponentsToAttach.Add(nameof(AiVoiceOutputComponent));
                    report.CreatedUiOrAssets.Add("XRAI_Canvas + Push-to-Talk & Transcription Display");
                    report.WiredBindings.Add("AiVoiceOutputComponent.audioSource -> AudioSource");
                    break;
                case ApplicationTemplateKind.VrTrainingAssistant:
                    report.ComponentsToAttach.Add(nameof(AiKnowledgeAssistantComponent));
                    report.ComponentsToAttach.Add(nameof(AiActionControllerComponent));
                    report.ComponentsToAttach.Add(nameof(AiEvaluatorComponent));
                    report.CreatedUiOrAssets.Add($"VR Builder Process '{app.TrainingProcedureName}'");
                    report.WiredBindings.Add("VR Builder Process -> RuntimeConfigurator");
                    break;
            }
            return report;
        }

        public static GameObject GenerateIntoActiveScene(AiApplicationDefinition app, AiApplicationBundle bundle)
        {
            string targetName = string.IsNullOrWhiteSpace(app.BoundGameObjectName)
                ? SanitizeGoName(app.Name)
                : app.BoundGameObjectName;

            GameObject go = GameObject.Find(targetName);
            if (go == null)
            {
                if (app.Template == ApplicationTemplateKind.IntelligentNpc && string.IsNullOrWhiteSpace(app.NpcTargetObjectName))
                {
                    go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                    go.name = targetName;
                    go.transform.position = new Vector3(0f, 1f, 0f);
                }
                else
                {
                    go = new GameObject(targetName);
                }
                Undo.RegisterCreatedObjectUndo(go, $"Create {app.Name}");
            }
            else
            {
                Undo.RecordObject(go, $"Update {app.Name}");
            }

            AiAssistantComponent assistant = GetOrAdd<AiAssistantComponent>(go);
            Undo.RecordObject(assistant, "Configure AiAssistantComponent");
            assistant.ConfigureProvider(
                app.ProviderKind,
                app.EndpointUrl,
                app.ProviderKind == LlmProviderKind.Mock ? "mock" : app.Model,
                app.SystemPrompt);
            assistant.ConfigureSession(app.SessionId);
            var providerSettings = new SerializedObject(assistant);
            providerSettings.FindProperty("bearerEnvVarName").stringValue = app.BearerEnvVarName;
            providerSettings.FindProperty("azureApiVersion").stringValue = app.AzureApiVersion;
            providerSettings.FindProperty("timeoutSeconds").floatValue = app.TimeoutSeconds;
            providerSettings.ApplyModifiedPropertiesWithoutUndo();

            if (app.MemoryMode != MemoryModeKind.None)
            {
                var mem = GetOrAdd<AiMemoryComponent>(go);
                SetSerializedString(mem, "sessionId", app.SessionId);
                SetSerializedInt(mem, "maxTurns", app.MaxMemoryTurns);
            }

            switch (app.Template)
            {
                case ApplicationTemplateKind.AiChatbot:
                    BuildAndWireChatUi(go, assistant, $"{app.Name} Chat");
                    break;

                case ApplicationTemplateKind.DocumentAssistant:
                    var kb = GetOrAdd<AiKnowledgeAssistantComponent>(go);
                    SetSerializedString(kb, "knowledgeBaseId", app.KnowledgeBaseId);
                    SetSerializedObjectRef(kb, "assistant", assistant);
                    BuildAndWireChatUi(go, assistant, $"{app.Name} (Docs & Citations)");
                    break;

                case ApplicationTemplateKind.ContextAwareAssistant:
                    GameObject targetGo = !string.IsNullOrWhiteSpace(app.ContextTargetObjectName)
                        ? GameObject.Find(app.ContextTargetObjectName) ?? go
                        : go;
                    var obs = GetOrAdd<AiSceneObserverComponent>(targetGo);
                    var objAssist = GetOrAdd<AiObjectAssistantComponent>(go);
                    SetSerializedObjectRef(objAssist, "targetObserver", obs);
                    SetSerializedObjectRef(objAssist, "assistant", assistant);
                    break;

                case ApplicationTemplateKind.IntelligentNpc:
                    var memNpc = GetOrAdd<AiMemoryComponent>(go);
                    var actNpc = GetOrAdd<AiActionControllerComponent>(go);
                    var npc = GetOrAdd<AiNpcControllerComponent>(go);
                    var anim = go.GetComponent<Animator>();
                    SetSerializedString(npc, "npcName", app.NpcName);
                    SetSerializedString(npc, "personalityPrompt", app.NpcPersonality);
                    SetSerializedObjectRef(npc, "assistant", assistant);
                    SetSerializedObjectRef(npc, "memory", memNpc);
                    SetSerializedObjectRef(npc, "actionController", actNpc);
                    if (anim != null) SetSerializedObjectRef(npc, "animator", anim);
                    BuildAndWireChatUi(go, assistant, $"Talk to {app.NpcName}");
                    break;

                case ApplicationTemplateKind.VoiceAssistant:
                    var audio = GetOrAdd<AudioSource>(go);
                    var voice = GetOrAdd<AiVoiceOutputComponent>(go);
                    SetSerializedObjectRef(voice, "audioSource", audio);
                    BuildAndWireChatUi(go, assistant, $"{app.Name} (Voice & Transcript)");
                    break;

                case ApplicationTemplateKind.VrTrainingAssistant:
                    var kbTr = GetOrAdd<AiKnowledgeAssistantComponent>(go);
                    SetSerializedString(kbTr, "knowledgeBaseId", app.KnowledgeBaseId);
                    SetSerializedObjectRef(kbTr, "assistant", assistant);
                    GetOrAdd<AiActionControllerComponent>(go);
                    GetOrAdd<AiEvaluatorComponent>(go);
                    AiApplicationStore.VrBuilderProcessGeneratorHook?.Invoke(app);
                    break;
            }

            app.BoundGameObjectName = targetName;
            app.AssociatedScenePath = UnityEngine.SceneManagement.SceneManager.GetActiveScene().path;
            if (app.Template == ApplicationTemplateKind.VrTrainingAssistant && app.TrainingSteps != null && app.TrainingSteps.Count > 0)
            {
                foreach (VrTrainingStepSpec st in app.TrainingSteps)
                {
                    if (!string.IsNullOrWhiteSpace(st.ApprovedInteractionId) && !app.AllowedActions.Contains(st.ApprovedInteractionId))
                        app.AllowedActions.Add(st.ApprovedInteractionId);
                    if (!string.IsNullOrWhiteSpace(st.TargetObjectName) && !app.AllowedTargetObjects.Contains(st.TargetObjectName))
                        app.AllowedTargetObjects.Add(st.TargetObjectName);
                }
                if (string.IsNullOrWhiteSpace(app.ExpectedObservedStateKey))
                {
                    app.ExpectedObservedStateKey = app.TrainingSteps[0].ExpectedObservedKey;
                    app.ExpectedObservedStateValue = app.TrainingSteps[0].ExpectedObservedValue;
                }
            }
            if (app.Readiness < ApplicationReadinessStatus.Generated)
            {
                app.Readiness = ApplicationReadinessStatus.Generated;
            }
            if (!bundle.Applications.Exists(a => a.ApplicationId == app.ApplicationId))
            {
                bundle.Applications.Add(app);
            }
            AiApplicationStore.Save(bundle);
            Selection.activeGameObject = go;
            return go;
        }

        private static void BuildAndWireChatUi(GameObject owner, AiAssistantComponent assistant, string headerText)
        {
            Canvas canvas = UnityEngine.Object.FindFirstObjectByType<Canvas>();
            if (canvas == null)
            {
                var cGo = new GameObject("XRAI_Canvas");
                Undo.RegisterCreatedObjectUndo(cGo, "Create XRAI_Canvas");
                canvas = cGo.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                cGo.AddComponent<CanvasScaler>();
                cGo.AddComponent<GraphicRaycaster>();
            }
            if (UnityEngine.Object.FindFirstObjectByType<EventSystem>() == null)
            {
                var esGo = new GameObject("EventSystem");
                Undo.RegisterCreatedObjectUndo(esGo, "Create EventSystem");
                esGo.AddComponent<EventSystem>();
                esGo.AddComponent<StandaloneInputModule>();
            }

            string panelName = $"{owner.name}_UI";
            Transform existingPanel = canvas.transform.Find(panelName);
            GameObject panel = existingPanel != null ? existingPanel.gameObject : new GameObject(panelName);
            if (existingPanel == null)
            {
                Undo.RegisterCreatedObjectUndo(panel, "Create AI UI Panel");
                panel.transform.SetParent(canvas.transform, false);
                var rt = panel.AddComponent<RectTransform>();
                rt.sizeDelta = new Vector2(460f, 300f);
                var img = panel.AddComponent<Image>();
                img.color = new Color(0.10f, 0.12f, 0.16f, 0.94f);
            }

            var chatUi = owner.GetComponent<AiChatUiComponent>() ?? Undo.AddComponent<AiChatUiComponent>(owner);

            InputField inputF = panel.GetComponentInChildren<InputField>();
            if (inputF == null)
            {
                var inGo = new GameObject("QuestionInput");
                inGo.transform.SetParent(panel.transform, false);
                var inRt = inGo.AddComponent<RectTransform>();
                inRt.anchoredPosition = new Vector2(-45f, -110f);
                inRt.sizeDelta = new Vector2(320f, 34f);
                inGo.AddComponent<Image>().color = new Color(0.16f, 0.19f, 0.25f, 1f);
                inputF = inGo.AddComponent<InputField>();
                var txtGo = new GameObject("Text");
                txtGo.transform.SetParent(inGo.transform, false);
                var txt = txtGo.AddComponent<Text>();
                txt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                txt.color = Color.white;
                txt.text = string.Empty;
                inputF.textComponent = txt;
            }

            Text respText = null;
            Transform respTr = panel.transform.Find("ResponseText");
            if (respTr != null) respText = respTr.GetComponent<Text>();
            if (respText == null)
            {
                var rGo = new GameObject("ResponseText");
                rGo.transform.SetParent(panel.transform, false);
                var rRt = rGo.AddComponent<RectTransform>();
                rRt.anchoredPosition = new Vector2(0f, 20f);
                rRt.sizeDelta = new Vector2(420f, 190f);
                respText = rGo.AddComponent<Text>();
                respText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                respText.color = new Color(0.90f, 0.92f, 0.95f, 1f);
                respText.text = $"{headerText} Ready.";
            }

            Transform btnTr = panel.transform.Find("SendButton");
            if (btnTr == null)
            {
                var bGo = new GameObject("SendButton");
                bGo.transform.SetParent(panel.transform, false);
                var bRt = bGo.AddComponent<RectTransform>();
                bRt.anchoredPosition = new Vector2(165f, -110f);
                bRt.sizeDelta = new Vector2(80f, 34f);
                bGo.AddComponent<Image>().color = new Color(0.55f, 0.36f, 0.96f, 1f);
                var btn = bGo.AddComponent<Button>();
                var blGo = new GameObject("Label");
                blGo.transform.SetParent(bGo.transform, false);
                var bl = blGo.AddComponent<Text>();
                bl.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                bl.color = Color.white;
                bl.alignment = TextAnchor.MiddleCenter;
                bl.text = "Send";
                UnityEventTools.AddPersistentListener(btn.onClick, chatUi.SubmitQuestion);
            }
            else
            {
                var existingBtn = btnTr.GetComponent<Button>();
                if (existingBtn != null && existingBtn.onClick.GetPersistentEventCount() == 0)
                    UnityEventTools.AddPersistentListener(existingBtn.onClick, chatUi.SubmitQuestion);
            }

            Transform clrTr = panel.transform.Find("ClearButton");
            if (clrTr == null)
            {
                var cGo = new GameObject("ClearButton");
                cGo.transform.SetParent(panel.transform, false);
                var cRt = cGo.AddComponent<RectTransform>();
                cRt.anchoredPosition = new Vector2(165f, -72f);
                cRt.sizeDelta = new Vector2(80f, 26f);
                cGo.AddComponent<Image>().color = new Color(0.22f, 0.25f, 0.32f, 1f);
                var cBtn = cGo.AddComponent<Button>();
                var clGo = new GameObject("Label");
                clGo.transform.SetParent(cGo.transform, false);
                var cl = clGo.AddComponent<Text>();
                cl.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                cl.color = Color.white;
                cl.alignment = TextAnchor.MiddleCenter;
                cl.text = "Clear";
                UnityEventTools.AddPersistentListener(cBtn.onClick, chatUi.ClearConversation);
            }

            SetSerializedObjectRef(chatUi, "assistant", assistant);
            SetSerializedObjectRef(chatUi, "questionInput", inputF);
            SetSerializedObjectRef(chatUi, "responseText", respText);
        }

        private static T GetOrAdd<T>(GameObject go) where T : Component
        {
            T comp = go.GetComponent<T>();
            if (comp == null) comp = Undo.AddComponent<T>(go);
            return comp;
        }

        private static void SetSerializedObjectRef(UnityEngine.Object target, string propName, UnityEngine.Object value)
        {
            if (target == null || value == null) return;
            var so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(propName);
            if (prop != null)
            {
                prop.objectReferenceValue = value;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void SetSerializedString(UnityEngine.Object target, string propName, string value)
        {
            if (target == null) return;
            var so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(propName);
            if (prop != null)
            {
                prop.stringValue = value ?? string.Empty;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void SetSerializedInt(UnityEngine.Object target, string propName, int value)
        {
            if (target == null) return;
            var so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(propName);
            if (prop != null)
            {
                prop.intValue = value;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static string SanitizeGoName(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "XRAI_Application";
            var chars = new List<char>(raw.Trim().Length);
            foreach (char c in raw.Trim())
            {
                chars.Add(char.IsLetterOrDigit(c) || c == '_' ? c : '_');
            }
            return new string(chars.ToArray());
        }
    }
}
