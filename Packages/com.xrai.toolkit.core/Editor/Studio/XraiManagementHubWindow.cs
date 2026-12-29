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
    /// Shared management surfaces for XR AI Studio profiles, schemas, actions, voice, templates, and diagnostics.
    /// </summary>
    public sealed partial class XraiManagementHubWindow : EditorWindow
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
            DiagnosticsAndEval,
            AiModels,
            Agents,
            ToolsAndMcp,
            VisionAndMultimodal,
            ReusableProfiles,
            AiServices
        }

        [SerializeField] private HubTab _activeTab = HubTab.AiProviders;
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
        [SerializeField] private string _memorySessionId = string.Empty;
        [SerializeField] private bool _inspectPersistentMemory;
        [SerializeField] private string _persistentMemoryOverridePath = string.Empty;
        private XraiMemoryInspection _memorySnapshot;
        private CancellationTokenSource _providerChecksLifetime;

        private void OnEnable() => _providerChecksLifetime = new CancellationTokenSource();

        private void OnDisable()
        {
            _providerChecksLifetime?.Cancel();
            _providerChecksLifetime?.Dispose();
            _providerChecksLifetime = null;
            _memorySnapshot = null;
        }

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
        [MenuItem("Tools/XR AI Toolkit/Managers/Evaluation Manager", priority = 105)]
        public static void OpenSchemas() => ShowTab(HubTab.SchemaBuilder);
        [MenuItem("Tools/XR AI Toolkit/Managers/Security & Governance", priority = 106)]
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
            AddNavBtn("1. AI Model Manager", HubTab.AiModels);
            AddNavBtn("2. Provider Manager", HubTab.AiProviders);
            AddNavBtn("3. Knowledge Base & RAG", HubTab.KnowledgeBases);
            AddNavBtn("4. Agent Manager", HubTab.Agents);
            AddNavBtn("5. Tools & MCP", HubTab.ToolsAndMcp);
            AddNavBtn("6. Scene & XR Context", HubTab.SceneContext);
            AddNavBtn("7. Memory Manager", HubTab.Memory);
            AddNavBtn("8. Voice & Audio", HubTab.VoiceConfig);
            AddNavBtn("9. Vision & Multimodal", HubTab.VisionAndMultimodal);
            AddNavBtn("10. System Prompt & Structured Output", HubTab.PromptLibrary);
            AddNavBtn("11. Evaluation Manager", HubTab.SchemaBuilder);
            AddNavBtn("12. Monitoring & Diagnostics", HubTab.DiagnosticsAndEval);
            AddNavBtn("13. Deployment Manager", HubTab.DeploymentProfiles);
            AddNavBtn("14. AI Service Manager", HubTab.AiServices);
            AddNavBtn("15. Workflow & Template", HubTab.WorkflowTemplates);
            AddNavBtn("16. Reusable Config Profiles", HubTab.ReusableProfiles);
            AddNavBtn("17. Security & Governance", HubTab.ActionRegistry);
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
                case HubTab.PromptLibrary: RenderPromptsTab(); RenderSchemaTab(); break;
                case HubTab.SceneContext: RenderSceneContextTab(); break;
                case HubTab.Memory: RenderMemoryTab(); break;
                case HubTab.SchemaBuilder: RenderEvaluationManagerTab(); break;
                case HubTab.ActionRegistry: RenderSecurityManagerTab(); break;
                case HubTab.VoiceConfig: RenderVoiceTab(); break;
                case HubTab.DeploymentProfiles: RenderDeploymentsTab(); break;
                case HubTab.WorkflowTemplates: RenderCurrentTemplatesManagerTab(); break;
                case HubTab.DiagnosticsAndEval: RenderDiagnosticsTab(); RenderRuntimeMonitoring(); break;
                case HubTab.AiModels: RenderModelManagerTab(); break;
                case HubTab.Agents: RenderAgentManagerTab(); break;
                case HubTab.ToolsAndMcp: RenderToolsManagerTab(); break;
                case HubTab.VisionAndMultimodal: RenderVisionManagerTab(); break;
                case HubTab.ReusableProfiles: RenderReusableProfilesManagerTab(); break;
                case HubTab.AiServices: RenderServiceManagerTab(); break;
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
            _content.Add(new Button(() =>
            {
                _providerChecksLifetime?.Cancel();
                _providerChecksLifetime?.Dispose();
                _providerChecksLifetime = new CancellationTokenSource();
                SetStatus("Provider discovery cancelled. Inference remains unverified.");
            }) { text = "Cancel Provider Discovery", style = { alignSelf = Align.FlexStart, marginBottom = 8 } });
            RenderProfileListSection<LlmProviderProfileAsset>("+ New LLM Provider Profile", llm =>
            {
                var info = new Label($"Kind={llm.providerKind} | Endpoint={llm.endpointUrl} | Model={llm.model} | Temp={llm.temperature:F2} | MaxTokens={llm.maxOutputTokens}")
                { style = { fontSize = 11, color = XraiEditorTheme.Current.SecondaryText, marginTop = 4 } };
                _content.Add(info);
                var routeQuality = new FloatField("Route Quality (0-5)") { value = llm.routingQualityScore };
                routeQuality.RegisterValueChangedCallback(e => { llm.routingQualityScore = Mathf.Clamp(e.newValue, 0f, 5f); EditorUtility.SetDirty(llm); });
                _content.Add(routeQuality);
                var routeLatency = new FloatField("Expected Latency (ms)") { value = llm.routingExpectedLatencyMs };
                routeLatency.RegisterValueChangedCallback(e => { llm.routingExpectedLatencyMs = Mathf.Max(0f, e.newValue); EditorUtility.SetDirty(llm); });
                _content.Add(routeLatency);
                var routeCost = new FloatField("Estimated Cost / 1K Tokens") { value = llm.routingCostPer1KTokens };
                routeCost.RegisterValueChangedCallback(e => { llm.routingCostPer1KTokens = Mathf.Max(0f, e.newValue); EditorUtility.SetDirty(llm); });
                _content.Add(routeCost);
                var routeVision = new Toggle("Route supports vision") { value = llm.routingSupportsVision };
                routeVision.RegisterValueChangedCallback(e => { llm.routingSupportsVision = e.newValue; EditorUtility.SetDirty(llm); });
                _content.Add(routeVision);
                var routeTools = new Toggle("Route supports tool calling") { value = llm.routingSupportsToolCalling };
                routeTools.RegisterValueChangedCallback(e => { llm.routingSupportsToolCalling = e.newValue; EditorUtility.SetDirty(llm); });
                _content.Add(routeTools);
                var routeTasks = new TextField("Route Task Types (comma separated)") { value = string.Join(",", llm.routingTaskTypes ?? Array.Empty<string>()) };
                routeTasks.RegisterValueChangedCallback(e => { llm.routingTaskTypes = e.newValue.Split(',').Select(task => task.Trim()).Where(task => task.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(); EditorUtility.SetDirty(llm); });
                _content.Add(routeTasks);
                var discovered = new Label { style = { fontSize = 11, whiteSpace = WhiteSpace.Normal, color = XraiEditorTheme.Current.SecondaryText } };
                Button testBtn = null;
                testBtn = new Button(async () =>
                {
                    testBtn.SetEnabled(false);
                    CancellationToken token = _providerChecksLifetime?.Token ?? CancellationToken.None;
                    try
                    {
                        SetStatus("Discovering provider models...");
                        discovered.text = string.Empty;
                        var opts = XraiConfigResolver.ResolveLlmOptions(null, llm, XraiConfigResolver.ActiveDeploymentProfile);
                        var result = await XraiManagementOperations.DiscoverProviderModelsAsync(opts, token);
                        if (this == null || token.IsCancellationRequested) return;
                        SetStatus(result.Message, !result.DiscoverySucceeded || !result.SelectedModelAvailable);
                        discovered.text = result.Models.Count > 0
                            ? "Discovered models: " + ToolkitDiagnosticRegistry.RedactSensitive(string.Join(", ", result.Models))
                            : "No model IDs verified.";
                    }
                    catch (Exception ex)
                    {
                        if (this != null && !token.IsCancellationRequested)
                            SetStatus("Provider check failed: " + ToolkitDiagnosticRegistry.RedactSensitive(ex.Message), true);
                    }
                    finally { if (this != null) testBtn.SetEnabled(true); }
                }) { text = "Discover Models (No Inference)", style = { alignSelf = Align.FlexStart, marginBottom = 8 } };
                _content.Add(testBtn);
                _content.Add(discovered);
            });
            var routeProfiles = FindAssets<LlmProviderProfileAsset>();
            var routeButton = new Button(() =>
            {
                WorkflowRunner.GlobalLlmRouter.ClearProviders();
                foreach (LlmProviderProfileAsset profile in routeProfiles)
                {
                    LlmGenerationOptions options = XraiConfigResolver.ResolveLlmOptions(null, profile, XraiConfigResolver.ActiveDeploymentProfile);
                    IAiAssistantProvider provider = CreateManagedProvider(options);
                    if (provider == null) continue;
                    WorkflowRunner.GlobalLlmRouter.AddProvider(provider, new LlmProviderRouteProfile
                    {
                        QualityScore = profile.routingQualityScore,
                        ExpectedLatencyMs = profile.routingExpectedLatencyMs,
                        CostPer1KTokens = profile.routingCostPer1KTokens,
                        SupportsVision = profile.routingSupportsVision,
                        SupportsToolCalling = profile.routingSupportsToolCalling,
                        TaskTypes = new List<string>(profile.routingTaskTypes ?? Array.Empty<string>())
                    });
                }
                SetStatus("Loaded " + routeProfiles.Count + " saved provider route profile(s) into the shared runtime chain.");
            }) { text = "Load Saved Provider Profiles into Shared Route Chain" };
            routeButton.style.marginTop = 8;
            _content.Add(routeButton);
            RenderProfileListSection<EmbeddingProviderProfileAsset>("+ New Embedding Profile");
        }

        private static IAiAssistantProvider CreateManagedProvider(LlmGenerationOptions options)
        {
            if (options == null) return null;
            switch (options.ProviderKind)
            {
                case LlmProviderKind.Ollama: return new OllamaLlmProvider(options);
                case LlmProviderKind.OpenAiCompatible: return new OpenAiCompatibleLlmProvider(options);
                case LlmProviderKind.Gemini: return new GeminiLlmProvider(options, new ManagedEnvironmentCredentialProvider(options.BearerEnvVarName));
                case LlmProviderKind.Claude: return new ClaudeLlmProvider(options, new ManagedEnvironmentCredentialProvider(options.BearerEnvVarName));
                case LlmProviderKind.AzureOpenAi: return new AzureOpenAiLlmProvider(options, new ManagedEnvironmentCredentialProvider(options.BearerEnvVarName));
                default: return null;
            }
        }

        private sealed class ManagedEnvironmentCredentialProvider : ICredentialProvider
        {
            private readonly string _environmentVariable;
            public ManagedEnvironmentCredentialProvider(string environmentVariable) { _environmentVariable = environmentVariable; }
            public string GetBearerToken() => string.IsNullOrWhiteSpace(_environmentVariable) ? null : Environment.GetEnvironmentVariable(_environmentVariable);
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
            RenderConfiguredKnowledgeControls();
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
            AddHeader("5. Memory Manager", "Configure profiles and inspect, export, or clear the actual application's session and persistent memory. Inspection and export redact recognized credentials; conversation text is never sent to diagnostics.");
            RenderProfileListSection<MemoryProfileAsset>("+ New Memory Profile", m =>
            {
                _content.Add(new Label($"MaxTurns={m.maxTurns} | TokenBudget={m.historyTokenBudget} | PersistToDisk={m.persistToDisk}") { style = { fontSize = 11, color = XraiEditorTheme.Current.SecondaryText, marginBottom = 4 } });
            });
            var sessionField = new TextField("Application Session ID") { value = _memorySessionId };
            sessionField.RegisterValueChangedCallback(e => { _memorySessionId = e.newValue; _memorySnapshot = null; });
            var assistantField = new ObjectField("Read Session ID from Assistant") { objectType = typeof(AiAssistantComponent), allowSceneObjects = true };
            assistantField.RegisterValueChangedCallback(e =>
            {
                if (e.newValue is AiAssistantComponent assistant)
                {
                    _memorySessionId = assistant.SessionId;
                    sessionField.SetValueWithoutNotify(_memorySessionId);
                    _memorySnapshot = null;
                    SetStatus("Assistant session selected. Inspect to load its memory.");
                }
            });
            _content.Add(assistantField);
            _content.Add(sessionField);
            var source = new Toggle("Use Persistent Storage") { value = _inspectPersistentMemory };
            source.RegisterValueChangedCallback(e => { _inspectPersistentMemory = e.newValue; _memorySnapshot = null; RebuildContent(); });
            _content.Add(source);
            if (_inspectPersistentMemory)
            {
                _content.Add(new Label("Default file: " + XraiManagementOperations.DefaultPersistentMemoryPath) { style = { whiteSpace = WhiteSpace.Normal, fontSize = 11 } });
                var persistentPath = new TextField("Persistent File Override (Optional)") { value = _persistentMemoryOverridePath };
                persistentPath.RegisterValueChangedCallback(e => { _persistentMemoryOverridePath = e.newValue; _memorySnapshot = null; });
                _content.Add(persistentPath);
            }
            var actions = new VisualElement { style = { flexDirection = FlexDirection.Row, marginTop = 8, marginBottom = 8 } };
            actions.Add(new Button(() =>
            {
                try
                {
                    _memorySnapshot = XraiManagementOperations.InspectMemory(_memorySessionId, _inspectPersistentMemory, _persistentMemoryOverridePath);
                    SetStatus($"Inspected {_memorySnapshot.Turns.Count} turn(s) from {_memorySnapshot.Storage} storage.");
                    RebuildContent();
                }
                catch (Exception ex) { _memorySnapshot = null; SetStatus(ToolkitDiagnosticRegistry.RedactSensitive(ex.Message), true); }
            }) { text = "Inspect / Refresh Memory" });
            actions.Add(new Button(() =>
            {
                try
                {
                    if (string.IsNullOrWhiteSpace(_memorySessionId)) throw new ArgumentException("Enter the application's session ID before exporting.");
                    string path = EditorUtility.SaveFilePanel("Export Redacted Conversation Memory", string.Empty, "xrai-memory-export.json", "json");
                    if (string.IsNullOrWhiteSpace(path)) return;
                    int count = XraiManagementOperations.ExportMemory(_memorySessionId, _inspectPersistentMemory, path, _persistentMemoryOverridePath);
                    SetStatus($"Exported {count} redacted turn(s) to the selected JSON file.");
                }
                catch (Exception ex) { SetStatus(ToolkitDiagnosticRegistry.RedactSensitive(ex.Message), true); }
            }) { text = "Export Redacted JSON" });
            actions.Add(new Button(() =>
            {
                try
                {
                    if (string.IsNullOrWhiteSpace(_memorySessionId)) throw new ArgumentException("Enter the application's session ID before clearing memory.");
                    string storage = _inspectPersistentMemory ? "persistent" : "session";
                    if (!EditorUtility.DisplayDialog("Clear Selected Conversation", $"Delete the selected session from {storage} memory? Other sessions and the other storage location are preserved.", "Clear Selected Session", "Cancel")) return;
                    bool removed = XraiManagementOperations.ClearMemory(_memorySessionId, _inspectPersistentMemory, _persistentMemoryOverridePath);
                    _memorySnapshot = null;
                    SetStatus(removed ? "Selected memory session cleared." : "No stored turns found for the selected session.");
                    RebuildContent();
                }
                catch (Exception ex) { SetStatus(ToolkitDiagnosticRegistry.RedactSensitive(ex.Message), true); }
            }) { text = _inspectPersistentMemory ? "Delete Persistent Session" : "Clear Session Memory" });
            _content.Add(actions);
            if (_memorySnapshot == null) return;
            _content.Add(new Label($"Snapshot: {_memorySnapshot.Storage}, {_memorySnapshot.Turns.Count} turn(s). Snapshot refresh is explicit; runtime requests may add turns after inspection.") { style = { whiteSpace = WhiteSpace.Normal, fontSize = 11 } });
            if (!string.IsNullOrWhiteSpace(_memorySnapshot.Summary))
                _content.Add(new TextField("Redacted Summary") { value = _memorySnapshot.Summary, multiline = true, isReadOnly = true });
            for (int index = 0; index < _memorySnapshot.Turns.Count; index++)
            {
                int selectedIndex = index;
                var turn = _memorySnapshot.Turns[index];
                _content.Add(new TextField($"{turn.TimestampUtc:O} | {turn.Role}") { value = turn.Content, multiline = true, isReadOnly = true });
                var replacement = new TextField("Replacement text") { multiline = true };
                _content.Add(replacement);
                _content.Add(new Button(() =>
                {
                    try
                    {
                        bool changed = XraiManagementOperations.EditMemoryTurn(_memorySessionId, _inspectPersistentMemory,
                            selectedIndex, turn.TimestampUtc, replacement.value, _persistentMemoryOverridePath);
                        _memorySnapshot = changed ? XraiManagementOperations.InspectMemory(_memorySessionId, _inspectPersistentMemory, _persistentMemoryOverridePath) : null;
                        SetStatus(changed ? "Selected turn updated; persistent replacements are redacted before saving." : "Conversation position changed. Inspect memory again before editing.", !changed);
                        RebuildContent();
                    }
                    catch (Exception ex) { SetStatus(ToolkitDiagnosticRegistry.RedactSensitive(ex.Message), true); }
                }) { text = "Replace Selected Turn" });
            }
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
