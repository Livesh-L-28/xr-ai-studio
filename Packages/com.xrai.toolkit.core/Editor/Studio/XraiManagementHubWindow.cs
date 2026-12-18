using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using XRAI.Toolkit.Components;
using XRAI.Toolkit.Runtime;
using XRAI.Toolkit.Runtime.Actions;
using XRAI.Toolkit.Runtime.Configuration;
using XRAI.Toolkit.Runtime.Context;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Evaluation;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Memory;
using XRAI.Toolkit.Runtime.Prompts;
using XRAI.Toolkit.Runtime.Providers;
using XRAI.Toolkit.Runtime.Validation;
using XRAI.Toolkit.Runtime.Voice;
using XRAI.Toolkit.Runtime.Workflow;

namespace XRAI.Toolkit.Studio.Editor
{
    /// <summary>
    /// Central 11-tool Management Hub for XR AI Studio profiles, schemas, actions, voice, templates, and diagnostics.
    /// </summary>
    public sealed class XraiManagementHubWindow : EditorWindow
    {
        public enum HubTab
        {
            AiProviders,
            KnowledgeBases,
            PromptLibrary,
            SceneContext,
            Memory,
            SchemaBuilder,
            ActionRegistry,
            VoiceConfig,
            DeploymentProfiles,
            WorkflowTemplates,
            DiagnosticsAndEval
        }

        private HubTab _activeTab = HubTab.AiProviders;
        private VisualElement _sidebar;
        private ScrollView _content;
        private Label _statusLbl;
        private string _statusText = "Ready.";
        private bool _statusErr;

        private string _kbTestQuery = "safety inspection";
        private string _schemaTestJson = "{\"answer\":\"ok\"}";
        private string _sttTestUrl = "http://127.0.0.1:8781/stt";
        private string _ttsTestUrl = "http://127.0.0.1:8782/tts";
        private string _ttsTestVoice = "af_heart";

        [MenuItem("Tools/XR AI Toolkit/Management Hub", priority = 15)]
        public static void ShowHub() => ShowTab(HubTab.AiProviders);

        [MenuItem("Tools/XR AI Toolkit/Managers/AI Provider Manager", priority = 100)]
        public static void OpenProviders() => ShowTab(HubTab.AiProviders);
        [MenuItem("Tools/XR AI Toolkit/Managers/Knowledge Base Manager", priority = 101)]
        public static void OpenKnowledge() => ShowTab(HubTab.KnowledgeBases);
        [MenuItem("Tools/XR AI Toolkit/Managers/Prompt Library", priority = 102)]
        public static void OpenPrompts() => ShowTab(HubTab.PromptLibrary);
        [MenuItem("Tools/XR AI Toolkit/Managers/Scene Context Builder", priority = 103)]
        public static void OpenSceneContext() => ShowTab(HubTab.SceneContext);
        [MenuItem("Tools/XR AI Toolkit/Managers/Memory Manager", priority = 104)]
        public static void OpenMemory() => ShowTab(HubTab.Memory);
        [MenuItem("Tools/XR AI Toolkit/Managers/Schema Builder", priority = 105)]
        public static void OpenSchemas() => ShowTab(HubTab.SchemaBuilder);
        [MenuItem("Tools/XR AI Toolkit/Managers/Action Registry", priority = 106)]
        public static void OpenActions() => ShowTab(HubTab.ActionRegistry);
        [MenuItem("Tools/XR AI Toolkit/Managers/Voice Configuration", priority = 107)]
        public static void OpenVoice() => ShowTab(HubTab.VoiceConfig);
        [MenuItem("Tools/XR AI Toolkit/Managers/Deployment Profiles", priority = 108)]
        public static void OpenDeployments() => ShowTab(HubTab.DeploymentProfiles);
        [MenuItem("Tools/XR AI Toolkit/Managers/Workflow Templates", priority = 109)]
        public static void OpenTemplates() => ShowTab(HubTab.WorkflowTemplates);
        [MenuItem("Tools/XR AI Toolkit/Managers/Diagnostics & Evaluation", priority = 110)]
        public static void OpenDiagnostics() => ShowTab(HubTab.DiagnosticsAndEval);

        public static void ShowTab(HubTab tab)
        {
            var win = GetWindow<XraiManagementHubWindow>();
            win.titleContent = new GUIContent("XR AI Management Hub");
            win.minSize = new Vector2(960, 620);
            win._activeTab = tab;
            win.RebuildContent();
            win.Show();
        }

        public void CreateGUI()
        {
            var root = rootVisualElement;
            root.style.backgroundColor = XraiEditorTheme.Current.MainCanvas;
            root.style.flexDirection = FlexDirection.Column;

            var topBar = new VisualElement
            {
                style =
                {
                    height = 42,
                    flexDirection = FlexDirection.Row,
                    alignItems = Align.Center,
                    justifyContent = Justify.SpaceBetween,
                    paddingLeft = 12,
                    paddingRight = 12,
                    backgroundColor = XraiEditorTheme.Current.PanelBackground,
                    borderBottomWidth = 1,
                    borderBottomColor = XraiEditorTheme.Current.StandardBorder
                }
            };
            var title = new Label("XR AI Studio — Management Hub")
            {
                style = { fontSize = 14, unityFontStyleAndWeight = FontStyle.Bold, color = XraiEditorTheme.Current.PrimaryText }
            };
            topBar.Add(title);
            _statusLbl = new Label(_statusText) { style = { fontSize = 11, color = XraiEditorTheme.Current.SecondaryText } };
            topBar.Add(_statusLbl);
            root.Add(topBar);

            var body = new VisualElement { style = { flexGrow = 1, flexDirection = FlexDirection.Row } };
            _sidebar = new VisualElement
            {
                style =
                {
                    width = 210,
                    backgroundColor = XraiEditorTheme.Current.PanelBackground,
                    borderRightWidth = 1,
                    borderRightColor = XraiEditorTheme.Current.StandardBorder,
                    paddingTop = 8,
                    paddingLeft = 6,
                    paddingRight = 6
                }
            };
            body.Add(_sidebar);

            _content = new ScrollView { style = { flexGrow = 1, paddingTop = 12, paddingLeft = 16, paddingRight = 16, paddingBottom = 16 } };
            body.Add(_content);
            root.Add(body);

            RebuildSidebar();
            RebuildContent();
        }

        private void SetStatus(string msg, bool isErr = false)
        {
            _statusText = msg ?? string.Empty;
            _statusErr = isErr;
            if (_statusLbl != null)
            {
                _statusLbl.text = _statusText;
                _statusLbl.style.color = isErr ? new Color(0.937f, 0.267f, 0.267f) : new Color(0.204f, 0.827f, 0.600f);
            }
        }

        private void RebuildSidebar()
        {
            if (_sidebar == null) return;
            _sidebar.Clear();
            AddNavBtn("1. AI Provider Manager", HubTab.AiProviders);
            AddNavBtn("2. Knowledge Base Manager", HubTab.KnowledgeBases);
            AddNavBtn("3. Prompt Library", HubTab.PromptLibrary);
            AddNavBtn("4. Scene Context Builder", HubTab.SceneContext);
            AddNavBtn("5. Memory Manager", HubTab.Memory);
            AddNavBtn("6. Schema Builder", HubTab.SchemaBuilder);
            AddNavBtn("7. Action Registry", HubTab.ActionRegistry);
            AddNavBtn("8. Voice Configuration", HubTab.VoiceConfig);
            AddNavBtn("9. Deployment Profiles", HubTab.DeploymentProfiles);
            AddNavBtn("10. Workflow Templates", HubTab.WorkflowTemplates);
            AddNavBtn("11. Diagnostics & Evaluation", HubTab.DiagnosticsAndEval);
        }

        private void AddNavBtn(string label, HubTab tab)
        {
            var btn = new Button(() => { _activeTab = tab; RebuildSidebar(); RebuildContent(); }) { text = label };
            btn.style.unityTextAlign = TextAnchor.MiddleLeft;
            btn.style.height = 28;
            btn.style.marginBottom = 3;
            btn.style.borderTopLeftRadius = 4;
            btn.style.borderTopRightRadius = 4;
            btn.style.borderBottomLeftRadius = 4;
            btn.style.borderBottomRightRadius = 4;
            btn.style.backgroundColor = _activeTab == tab ? XraiEditorTheme.Current.PrimaryAccent : Color.clear;
            btn.style.color = XraiEditorTheme.Current.PrimaryText;
            _sidebar.Add(btn);
        }

        private void RebuildContent()
        {
            if (_content == null) return;
            _content.Clear();
            switch (_activeTab)
            {
                case HubTab.AiProviders: RenderProvidersTab(); break;
                case HubTab.KnowledgeBases: RenderKnowledgeTab(); break;
                case HubTab.PromptLibrary: RenderPromptsTab(); break;
                case HubTab.SceneContext: RenderSceneContextTab(); break;
                case HubTab.Memory: RenderMemoryTab(); break;
                case HubTab.SchemaBuilder: RenderSchemaTab(); break;
                case HubTab.ActionRegistry: RenderActionsTab(); break;
                case HubTab.VoiceConfig: RenderVoiceTab(); break;
                case HubTab.DeploymentProfiles: RenderDeploymentsTab(); break;
                case HubTab.WorkflowTemplates: RenderTemplatesTab(); break;
                case HubTab.DiagnosticsAndEval: RenderDiagnosticsTab(); break;
            }
        }

        private void AddHeader(string title, string subtitle)
        {
            var h = new Label(title) { style = { fontSize = 16, unityFontStyleAndWeight = FontStyle.Bold, color = XraiEditorTheme.Current.PrimaryText } };
            var s = new Label(subtitle) { style = { fontSize = 11, color = XraiEditorTheme.Current.SecondaryText, marginBottom = 10, whiteSpace = WhiteSpace.Normal } };
            _content.Add(h);
            _content.Add(s);
        }

        private static List<T> FindAssets<T>() where T : UnityEngine.Object
        {
            var list = new List<T>();
            foreach (string guid in AssetDatabase.FindAssets($"t:{typeof(T).Name}"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var asset = AssetDatabase.LoadAssetAtPath<T>(path);
                if (asset != null) list.Add(asset);
            }
            return list;
        }

        private void RenderProfileListSection<T>(string createLabel, Action<T> drawExtra = null) where T : XraiVersionedProfileAsset
        {
            var createBtn = new Button(() =>
            {
                XraiProfileInspectorHelper.CreateProfileAsset(typeof(T), typeof(T).Name);
                SetStatus($"Created {typeof(T).Name}.");
                RebuildContent();
            }) { text = createLabel };
            createBtn.style.alignSelf = Align.FlexStart;
            createBtn.style.marginBottom = 8;
            _content.Add(createBtn);

            var assets = FindAssets<T>();
            if (assets.Count == 0)
            {
                _content.Add(new Label($"No {typeof(T).Name} assets found in project.") { style = { color = XraiEditorTheme.Current.SecondaryText } });
                return;
            }

            foreach (T asset in assets)
            {
                var card = new VisualElement
                {
                    style =
                    {
                        backgroundColor = XraiEditorTheme.Current.NodeSurface,
                        borderTopWidth = 1, borderBottomWidth = 1, borderLeftWidth = 1, borderRightWidth = 1,
                        borderTopColor = XraiEditorTheme.Current.StandardBorder, borderBottomColor = XraiEditorTheme.Current.StandardBorder,
                        borderLeftColor = XraiEditorTheme.Current.StandardBorder, borderRightColor = XraiEditorTheme.Current.StandardBorder,
                        borderTopLeftRadius = 6, borderTopRightRadius = 6, borderBottomLeftRadius = 6, borderBottomRightRadius = 6,
                        paddingTop = 8, paddingBottom = 8, paddingLeft = 10, paddingRight = 10, marginBottom = 8
                    }
                };
                var row = new VisualElement { style = { flexDirection = FlexDirection.Row, justifyContent = Justify.SpaceBetween, alignItems = Align.Center } };
                row.Add(new Label($"{asset.name} ({AssetDatabase.GetAssetPath(asset)})") { style = { unityFontStyleAndWeight = FontStyle.Bold, color = XraiEditorTheme.Current.PrimaryText } });

                var btns = new VisualElement { style = { flexDirection = FlexDirection.Row } };
                btns.Add(new Button(() => { Selection.activeObject = asset; EditorGUIUtility.PingObject(asset); }) { text = "Select / Edit" });
                btns.Add(new Button(() =>
                {
                    string src = AssetDatabase.GetAssetPath(asset);
                    string dst = AssetDatabase.GenerateUniqueAssetPath(src.Replace(".asset", "_Copy.asset"));
                    AssetDatabase.CopyAsset(src, dst);
                    AssetDatabase.SaveAssets();
                    SetStatus($"Duplicated to {dst}");
                    RebuildContent();
                }) { text = "Duplicate" });
                row.Add(btns);
                card.Add(row);
                drawExtra?.Invoke(asset);
                _content.Add(card);
            }
        }

        private void RenderProvidersTab()
        {
            AddHeader("1. AI Provider Manager", "Create, duplicate, test, and manage reusable LLMProviderProfileAsset and EmbeddingProviderProfileAsset configurations.");
            RenderProfileListSection<LlmProviderProfileAsset>("+ New LLM Provider Profile", llm =>
            {
                var info = new Label($"Kind={llm.providerKind} | Endpoint={llm.endpointUrl} | Model={llm.model} | Temp={llm.temperature:F2} | MaxTokens={llm.maxOutputTokens}")
                { style = { fontSize = 11, color = XraiEditorTheme.Current.SecondaryText, marginTop = 4 } };
                _content.Add(info);
                var testBtn = new Button(async () =>
                {
                    SetStatus($"Testing {llm.model} at {llm.endpointUrl}...");
                    var opts = XraiConfigResolver.ResolveLlmOptions(null, llm, XraiConfigResolver.ActiveDeploymentProfile);
                    if (llm.providerKind == LlmProviderKind.Ollama)
                    {
                        var p = new OllamaLlmProvider(opts);
                        var models = await p.DiscoverModelsAsync(CancellationToken.None);
                        EditorApplication.delayCall += () => SetStatus($"Ollama OK ({models.Models.Count} models): {string.Join(", ", models.Models)}");
                    }
                    else
                    {
                        SetStatus($"Profile {llm.name} configured ({llm.providerKind}).");
                    }
                }) { text = "Test / Discover Models", style = { alignSelf = Align.FlexStart, marginBottom = 8 } };
                _content.Add(testBtn);
            });
            RenderProfileListSection<EmbeddingProviderProfileAsset>("+ New Embedding Profile");
        }

        private void RenderKnowledgeTab()
        {
            AddHeader("2. Knowledge Base Manager", "Manage KnowledgeBaseProfileAsset instances, ingest documents, inspect chunk counts, and test retrieval.");
            RenderProfileListSection<KnowledgeBaseProfileAsset>("+ New Knowledge Base Profile", kb =>
            {
                _content.Add(new Label($"KB ID={kb.knowledgeBaseId} | Mode={kb.retrievalMode} | Chunk={kb.chunkSizeChars}/{kb.chunkOverlapChars} | TopK={kb.topK}")
                { style = { fontSize = 11, color = XraiEditorTheme.Current.SecondaryText, marginBottom = 4 } });
            });
            var qField = new TextField("Test Retrieval Query") { value = _kbTestQuery };
            qField.RegisterValueChangedCallback(e => _kbTestQuery = e.newValue);
            _content.Add(qField);
            _content.Add(new Button(async () =>
            {
                var kp = XraiToolkitServices.KnowledgeProvider;
                if (kp == null) { SetStatus("No active IKnowledgeProvider in current session; ingest documents in a RAG node first.", true); return; }
                var res = await kp.RetrieveAsync(new KnowledgeQuery { QueryText = _kbTestQuery, TopK = 4 }, CancellationToken.None);
                SetStatus($"Retrieved {res.Evidence?.Count ?? 0} chunks.");
            }) { text = "Run Retrieval Check", style = { alignSelf = Align.FlexStart, marginTop = 4 } });
        }

        private void RenderPromptsTab()
        {
            AddHeader("3. Prompt Library", "Create and manage reusable SystemPromptTemplateAsset definitions.");
            RenderProfileListSection<SystemPromptTemplateAsset>("+ New Prompt Template", sp =>
            {
                string preview = SystemPromptAssembler.BuildSystemPrompt(new SystemPromptConfig { Role = sp.assistantRole, Instructions = sp.instructions }, SceneManager.GetActiveScene().name);
                _content.Add(new Label(preview) { style = { fontSize = 10, color = XraiEditorTheme.Current.SecondaryText, whiteSpace = WhiteSpace.Normal, marginBottom = 6 } });
            });
        }

        private void RenderSceneContextTab()
        {
            AddHeader("4. Scene Context Builder", "Inspect registered SemanticSceneObjects in the active scene and manage SceneContextProfileAsset.");
            RenderProfileListSection<SceneContextProfileAsset>("+ New Scene Context Profile");
            var snap = new ContextManager().CaptureContext("hub", "studio", "preview");
            _content.Add(new Label($"Captured Scene Context Properties: {snap.Properties.Count}") { style = { unityFontStyleAndWeight = FontStyle.Bold, color = XraiEditorTheme.Current.PrimaryText, marginTop = 8 } });
            foreach (var kv in snap.Properties)
            {
                _content.Add(new Label($"- {kv.Key} = {kv.Value}") { style = { fontSize = 11, color = XraiEditorTheme.Current.SecondaryText } });
            }
        }

        private void RenderMemoryTab()
        {
            AddHeader("5. Memory Manager", "Manage MemoryProfileAsset defaults and inspect/clear session memory.");
            RenderProfileListSection<MemoryProfileAsset>("+ New Memory Profile", m =>
            {
                _content.Add(new Label($"MaxTurns={m.maxTurns} | TokenBudget={m.historyTokenBudget} | PersistToDisk={m.persistToDisk}") { style = { fontSize = 11, color = XraiEditorTheme.Current.SecondaryText, marginBottom = 4 } });
            });
        }

        private void RenderSchemaTab()
        {
            AddHeader("6. Schema Builder", "Create StructuredSchemaAsset files and test JSON payloads against SchemaValidatorEngine.");
            var createBtn = new Button(() =>
            {
                if (!AssetDatabase.IsValidFolder("Assets/XRAI")) AssetDatabase.CreateFolder("Assets", "XRAI");
                if (!AssetDatabase.IsValidFolder("Assets/XRAI/Schemas")) AssetDatabase.CreateFolder("Assets/XRAI", "Schemas");
                var schema = CreateInstance<StructuredSchemaAsset>();
                schema.schemaName = "NewResponseSchema";
                string path = AssetDatabase.GenerateUniqueAssetPath("Assets/XRAI/Schemas/NewResponseSchema.asset");
                AssetDatabase.CreateAsset(schema, path);
                AssetDatabase.SaveAssets();
                Selection.activeObject = schema;
                SetStatus($"Created schema at {path}");
                RebuildContent();
            }) { text = "+ New StructuredSchemaAsset", style = { alignSelf = Align.FlexStart, marginBottom = 8 } };
            _content.Add(createBtn);

            var schemas = FindAssets<StructuredSchemaAsset>();
            var jsonField = new TextField("Sample JSON to Validate") { value = _schemaTestJson, multiline = true };
            jsonField.RegisterValueChangedCallback(e => _schemaTestJson = e.newValue);
            _content.Add(jsonField);

            foreach (var s in schemas)
            {
                var row = new VisualElement { style = { flexDirection = FlexDirection.Row, justifyContent = Justify.SpaceBetween, marginTop = 6 } };
                row.Add(new Label($"{s.schemaName} ({s.fields?.Count ?? 0} fields)") { style = { color = XraiEditorTheme.Current.PrimaryText } });
                var btns = new VisualElement { style = { flexDirection = FlexDirection.Row } };
                btns.Add(new Button(() => { Selection.activeObject = s; EditorGUIUtility.PingObject(s); }) { text = "Edit" });
                btns.Add(new Button(() =>
                {
                    var res = SchemaValidatorEngine.ValidateAgainstSchema(_schemaTestJson, s);
                    SetStatus(res.IsValid ? $"Schema '{s.schemaName}' VALID." : $"Schema '{s.schemaName}' INVALID: {string.Join("; ", res.Errors)}", !res.IsValid);
                }) { text = "Validate Sample JSON" });
                row.Add(btns);
                _content.Add(row);
            }
        }

        private void RenderActionsTab()
        {
            AddHeader("7. Action Registry", "Inspect registered AiActionDefinitions and manage ActionConfigurationProfileAsset guardrails.");
            RenderProfileListSection<ActionConfigurationProfileAsset>("+ New Action Guardrail Profile");
            var reg = XraiToolkitServices.ActionRegistry;
            if (reg == null || reg.All.Count == 0)
            {
                _content.Add(new Label("No active actions registered in XraiToolkitServices.ActionRegistry yet.") { style = { color = XraiEditorTheme.Current.SecondaryText, marginTop = 8 } });
                return;
            }
            foreach (var act in reg.All)
            {
                _content.Add(new Label($"- {act.ActionId} | Confirm={act.RequiresConfirmation} | {act.Description}") { style = { fontSize = 11, color = XraiEditorTheme.Current.PrimaryText } });
            }
        }

        private void RenderVoiceTab()
        {
            AddHeader("8. Voice Configuration", "Manage STT/TTS profiles, inspect Microphone devices, and test isolated Faster Whisper & Kokoro endpoints.");
            var devs = AiMicrophoneRecorder.GetAvailableDevices();
            _content.Add(new Label(devs.Length == 0 ? "Microphone devices: None detected" : $"Microphone devices ({devs.Length}): {string.Join(", ", devs)}")
            { style = { color = devs.Length == 0 ? new Color(0.984f, 0.749f, 0.141f) : new Color(0.204f, 0.827f, 0.600f), marginBottom = 8 } });

            var sttField = new TextField("STT Endpoint (Faster Whisper)") { value = _sttTestUrl };
            sttField.RegisterValueChangedCallback(e => _sttTestUrl = e.newValue);
            _content.Add(sttField);
            _content.Add(new Button(async () =>
            {
                SetStatus($"Testing STT {_sttTestUrl}...");
                byte[] wav = WavUtility.EncodePcm16Wav(new float[16000], 1, 16000);
                var res = await new RestSpeechToTextProvider(_sttTestUrl).TranscribeAsync(new VoiceRequest { AudioWavBytes = wav, Language = "en", SessionId = "hub-test" }, CancellationToken.None);
                EditorApplication.delayCall += () => SetStatus(res.Succeeded ? $"STT OK: '{res.Transcript}'" : $"STT: {res.Error?.Code} {res.Error?.Message}", !res.Succeeded);
            }) { text = "Test STT Endpoint", style = { alignSelf = Align.FlexStart, marginBottom = 8 } });

            var ttsField = new TextField("TTS Endpoint (Kokoro)") { value = _ttsTestUrl };
            ttsField.RegisterValueChangedCallback(e => _ttsTestUrl = e.newValue);
            _content.Add(ttsField);
            var voiceField = new TextField("TTS Voice ID") { value = _ttsTestVoice };
            voiceField.RegisterValueChangedCallback(e => _ttsTestVoice = e.newValue);
            _content.Add(voiceField);
            _content.Add(new Button(async () =>
            {
                SetStatus($"Testing TTS {_ttsTestUrl}...");
                var res = await new RestTextToSpeechProvider(_ttsTestUrl, new VoiceConfiguration { VoiceId = _ttsTestVoice }).SynthesizeAsync(new VoiceRequest { Text = "XR AI Studio voice system ready.", VoiceId = _ttsTestVoice, Language = "en", SessionId = "hub-test" }, CancellationToken.None);
                EditorApplication.delayCall += () => SetStatus(res.Succeeded ? $"TTS OK: {res.SynthesizedAudioWav?.Length ?? 0} bytes" : $"TTS: {res.Error?.Code} {res.Error?.Message}", !res.Succeeded);
            }) { text = "Test TTS Endpoint", style = { alignSelf = Align.FlexStart, marginBottom = 10 } });

            RenderProfileListSection<SttProviderProfileAsset>("+ New STT Profile");
            RenderProfileListSection<TtsProviderProfileAsset>("+ New TTS Profile");
            RenderProfileListSection<VoiceConfigurationProfileAsset>("+ New Voice Config Profile");
        }

        private void RenderDeploymentsTab()
        {
            AddHeader("9. Deployment Profiles", "Configure Development, Staging, Production, and Quest environment overrides.");
            _content.Add(new Label($"Active Deployment Profile: {(XraiConfigResolver.ActiveDeploymentProfile != null ? XraiConfigResolver.ActiveDeploymentProfile.name : "(None)")}")
            { style = { unityFontStyleAndWeight = FontStyle.Bold, color = XraiEditorTheme.Current.PrimaryText, marginBottom = 8 } });
            RenderProfileListSection<DeploymentProfileAsset>("+ New Deployment Profile", dep =>
            {
                _content.Add(new Button(() =>
                {
                    XraiConfigResolver.ActiveDeploymentProfile = dep;
                    SetStatus($"Active deployment set to {dep.name}");
                    RebuildContent();
                }) { text = "Set Active Deployment", style = { alignSelf = Align.FlexStart, marginBottom = 6 } });
            });
        }

        private void RenderTemplatesTab()
        {
            AddHeader("10. Workflow Templates", "Browse prebuilt XR AI Studio templates and open them directly in XR AI Studio.");
            foreach (XraiWorkflowTemplateKind kind in Enum.GetValues(typeof(XraiWorkflowTemplateKind)))
            {
                WorkflowGraph preview = XraiWorkflowTemplates.BuildTemplate(kind);
                var row = new VisualElement { style = { flexDirection = FlexDirection.Row, justifyContent = Justify.SpaceBetween, alignItems = Align.Center, marginBottom = 6, paddingTop = 6, paddingBottom = 6, paddingLeft = 8, paddingRight = 8, backgroundColor = XraiEditorTheme.Current.NodeSurface } };
                var left = new VisualElement();
                left.Add(new Label(preview.WorkflowName) { style = { unityFontStyleAndWeight = FontStyle.Bold, color = XraiEditorTheme.Current.PrimaryText } });
                left.Add(new Label($"{kind} | Nodes={preview.Nodes.Count} | Edges={preview.Edges.Count}") { style = { fontSize = 11, color = XraiEditorTheme.Current.SecondaryText } });
                row.Add(left);
                row.Add(new Button(() =>
                {
                    switch (kind)
                    {
                        case XraiWorkflowTemplateKind.BasicAiChatbot: XraiWorkflowTemplates.OpenBasicChatbot(); break;
                        case XraiWorkflowTemplateKind.KnowledgeAssistant: XraiWorkflowTemplates.OpenKnowledgeAssistant(); break;
                        case XraiWorkflowTemplateKind.SceneAwareAssistant: XraiWorkflowTemplates.OpenSceneAware(); break;
                        case XraiWorkflowTemplateKind.VoiceAssistant: XraiWorkflowTemplates.OpenVoiceAssistant(); break;
                        case XraiWorkflowTemplateKind.InteractiveAiAssistant: XraiWorkflowTemplates.OpenInteractiveAssistant(); break;
                        case XraiWorkflowTemplateKind.IntelligentNpc: XraiWorkflowTemplates.OpenIntelligentNpc(); break;
                        case XraiWorkflowTemplateKind.XrTrainingAssistant: XraiWorkflowTemplates.OpenXrTraining(); break;
                        default: XraiWorkflowTemplates.OpenCustomWorkflow(); break;
                    }
                    SetStatus($"Opened template '{preview.WorkflowName}' in XR AI Studio.");
                }) { text = "Open in Studio" });
                _content.Add(row);
            }
        }

        private void RenderDiagnosticsTab()
        {
            AddHeader("11. Diagnostics & Evaluation", "Run Workflow Doctor checks, inspect ToolkitDiagnosticRegistry events, and verify EvaluationRunner readiness.");
            _content.Add(new Button(() =>
            {
                var studio = HasOpenInstances<XraiMainWorkspaceWindow>() ? GetWindow<XraiMainWorkspaceWindow>() : null;
                if (studio == null) { SetStatus("Open XR AI Studio to run Doctor on the active graph.", true); return; }
                SetStatus("Run Doctor directly from the XR AI Studio toolbar.");
            }) { text = "Check Studio Status", style = { alignSelf = Align.FlexStart, marginBottom = 8 } });

            var events = ToolkitDiagnosticRegistry.GetEventsSnapshot();
            _content.Add(new Label($"Diagnostic Events Recorded: {events.Count}") { style = { unityFontStyleAndWeight = FontStyle.Bold, color = XraiEditorTheme.Current.PrimaryText } });
            foreach (var ev in events.Take(15))
            {
                _content.Add(new Label($"[{ev.Source}] {ev.Message}") { style = { fontSize = 11, color = XraiEditorTheme.Current.SecondaryText } });
            }
        }
    }
}
