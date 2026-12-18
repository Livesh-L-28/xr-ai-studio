using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using VRBuilder.Core;
using VRBuilder.Core.Configuration;
using VRBuilder.Core.Editor;
using VRBuilder.Core.Editor.ProcessAssets;
using XRAI.Toolkit.Runtime;
using XRAI.Toolkit.Runtime.Context;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Evaluation;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Providers;
using XRAI.Toolkit.Runtime.Session;
using XRAI.Toolkit.VRBuilder;
using XRAI.Toolkit.VRBuilder.Editor.Profiles;
using XRAI.Toolkit.VRBuilder.Editor.Services;

namespace XRAI.Toolkit.VRBuilder.Editor.VisualStudio
{
    /// <summary>
    /// No-code XR AI Visual Workflow Studio & 10-Section Unified Workspace with Welcome Screen,
    /// 4-Step Guided Creation Wizard, Reusable Resource Profiles, Simple/Advanced Inspector,
    /// Connection Suggestions, and Unified Run Workflow execution.
    /// </summary>
    public class VisualWorkflowStudioWindow : EditorWindow
    {
        private enum WorkspaceTab
        {
            Overview,
            AiModels,
            KnowledgeBases,
            SceneContext,
            Memory,
            Workflows,
            Evaluation,
            Voice,
            Playground,
            SettingsDiagnostics,
            Wizard
        }

        private static readonly string[] TabLabels =
        {
            "1. Overview",
            "2. AI Models",
            "3. Knowledge Bases",
            "4. Scene Context",
            "5. Memory",
            "6. Workflows",
            "7. Evaluation",
            "8. Voice",
            "9. Playground",
            "10. Settings"
        };

        private readonly Dictionary<WorkspaceTab, Button> _navButtons = new Dictionary<WorkspaceTab, Button>();
        private WorkspaceTab _activeTab = WorkspaceTab.Overview;
        private ToolkitProfileBundle _profileBundle;
        private WelcomePresetKind _wizardPreset = WelcomePresetKind.AiChatAssistant;
        private int _wizardStep = 1;
        private string _wizardProviderMode = "ollama";
        private string _wizardModel = "qwen3:4b";
        private string _wizardInstructions = "You are a concise, safety-focused XR assistant.";
        private string _wizardConnStatus = "Not tested yet.";

        private WorkflowGraph _graph;
        private WorkflowNode _selectedNode;
        private bool _advancedMode = false;
        private VisualElement _rootContent;
        private VisualWorkflowGraphView _graphView;
        private VisualElement _libraryList;
        private VisualElement _inspectorContainer;
        private Label _statusLabel;
        private string _searchQuery = string.Empty;
        private string _currentFilePath = string.Empty;

        private readonly Stack<string> _undoStack = new Stack<string>();
        private readonly Stack<string> _redoStack = new Stack<string>();
        private string _lastSnapshotJson = string.Empty;
        private List<string> _discoveredModels = new List<string>();
        private string _playgroundOutput = string.Empty;
        private CancellationTokenSource _inferenceCts;

        // Unified runtime execution state
        private IProcess _runningProcess;
        private bool _isExecutingWorkflow;
        private bool _chapterActivated;
        private int _executionTicks;

        [MenuItem("Tools/XR AI Toolkit/Visual Workflow Studio")]
        public static void ShowWindow()
        {
            VisualWorkflowStudioWindow win = GetWindow<VisualWorkflowStudioWindow>("XR AI Visual Workflow Studio");
            win.minSize = new Vector2(1140f, 680f);
        }

        public static void OpenWithGraph(WorkflowGraph graph, string filePath = "")
        {
            VisualWorkflowStudioWindow win = GetWindow<VisualWorkflowStudioWindow>("XR AI Visual Workflow Studio");
            win.minSize = new Vector2(1140f, 680f);
            win.SetGraph(graph, filePath);
            win.SwitchTab(WorkspaceTab.Workflows);
        }

        private void OnDisable()
        {
            StopWorkflowExecution();
        }

        private void CreateGUI()
        {
            if (_profileBundle == null) _profileBundle = ToolkitProfileStore.Load();
            if (_graph == null)
            {
                _graph = VisualWorkflowTemplates.CreateTemplate(VisualTemplateKind.BasicAiAssistant);
                _lastSnapshotJson = _graph.ToJson();
            }

            VisualElement root = rootVisualElement;
            root.Clear();
            root.style.flexDirection = FlexDirection.Column;

            root.Add(BuildToolbar());
            var shell = new VisualElement { style = { flexGrow = 1, flexDirection = FlexDirection.Row } };
            shell.Add(BuildWorkspaceNavRail());
            _rootContent = new VisualElement { style = { flexGrow = 1, flexDirection = FlexDirection.Row } };
            shell.Add(_rootContent);
            root.Add(shell);

            _statusLabel = new Label("Welcome to XR AI Visual Workflow Studio. Choose a template or open a workflow.");
            _statusLabel.style.paddingLeft = 8;
            _statusLabel.style.paddingTop = 4;
            _statusLabel.style.paddingBottom = 4;
            _statusLabel.style.backgroundColor = new Color(0.16f, 0.16f, 0.16f);
            root.Add(_statusLabel);

            RenderCurrentView();
        }

        private VisualElement BuildWorkspaceNavRail()
        {
            _navButtons.Clear();
            var rail = new VisualElement { style = { width = 155, borderRightWidth = 1, borderRightColor = new Color(0.1f, 0.1f, 0.1f), paddingLeft = 6, paddingRight = 6, paddingTop = 8, backgroundColor = new Color(0.19f, 0.19f, 0.2f) } };
            rail.Add(new Label("XR AI Studio") { style = { unityFontStyleAndWeight = FontStyle.Bold, marginBottom = 6 } });
            for (int i = 0; i < TabLabels.Length; i++)
            {
                WorkspaceTab tab = (WorkspaceTab)i;
                var btn = new Button(() => SwitchTab(tab)) { text = TabLabels[i] };
                btn.style.unityTextAlign = TextAnchor.MiddleLeft;
                _navButtons[tab] = btn;
                if (_activeTab == tab) btn.style.backgroundColor = new Color(0.24f, 0.42f, 0.65f);
                rail.Add(btn);
            }
            return rail;
        }

        private void SwitchTab(WorkspaceTab tab)
        {
            _activeTab = tab;
            foreach (var kvp in _navButtons)
            {
                kvp.Value.style.backgroundColor = kvp.Key == tab ? new Color(0.24f, 0.42f, 0.65f) : StyleKeyword.Null;
            }
            RenderCurrentView();
        }

        private void RenderCurrentView()
        {
            if (_rootContent == null) return;
            _rootContent.Clear();
            if (_profileBundle == null) _profileBundle = ToolkitProfileStore.Load();

            switch (_activeTab)
            {
                case WorkspaceTab.Overview:
                    _rootContent.Add(BuildWelcomeView());
                    break;
                case WorkspaceTab.Wizard:
                    _rootContent.Add(BuildGuidedWizardView());
                    break;
                case WorkspaceTab.AiModels:
                    _rootContent.Add(WorkspaceSectionsView.BuildAiModelsSection(_profileBundle, _graph, RenderCurrentView, SetStatus));
                    break;
                case WorkspaceTab.KnowledgeBases:
                    _rootContent.Add(WorkspaceSectionsView.BuildKnowledgeBasesSection(_profileBundle, RenderCurrentView, SetStatus));
                    break;
                case WorkspaceTab.SceneContext:
                    _rootContent.Add(WorkspaceSectionsView.BuildSceneContextSection(_profileBundle, SetStatus));
                    break;
                case WorkspaceTab.Memory:
                    _rootContent.Add(WorkspaceSectionsView.BuildMemorySection(_profileBundle, SetStatus));
                    break;
                case WorkspaceTab.Evaluation:
                    _rootContent.Add(WorkspaceSectionsView.BuildEvaluationSection(_profileBundle, SetStatus));
                    break;
                case WorkspaceTab.Voice:
                    _rootContent.Add(WorkspaceSectionsView.BuildVoiceSection(_profileBundle, SetStatus));
                    break;
                case WorkspaceTab.Playground:
                    _rootContent.Add(WorkspaceSectionsView.BuildPlaygroundSection(_profileBundle, SetStatus));
                    break;
                case WorkspaceTab.SettingsDiagnostics:
                    _rootContent.Add(WorkspaceSectionsView.BuildSettingsDiagnosticsSection(SetStatus));
                    break;
                case WorkspaceTab.Workflows:
                    _rootContent.Add(BuildLeftLibraryPanel());
                    _rootContent.Add(BuildCenterCanvasPanel());
                    _rootContent.Add(BuildRightInspectorPanel());
                    _graphView.LoadGraph(_graph);
                    RefreshInspector();
                    break;
            }
        }

        private VisualElement BuildToolbar()
        {
            var bar = new Toolbar();
            bar.Add(new ToolbarButton(() => SwitchTab(WorkspaceTab.Overview)) { text = "Welcome" });
            bar.Add(new ToolbarButton(() => { SetGraph(new WorkflowGraph { WorkflowName = "New Workflow", ProcessName = "XRAI_New_Process" }); SwitchTab(WorkspaceTab.Workflows); }) { text = "New" });
            bar.Add(new ToolbarButton(OpenWorkflowFile) { text = "Open" });
            bar.Add(new ToolbarButton(SaveWorkflowFile) { text = "Save" });
            bar.Add(new ToolbarButton(PerformUndo) { text = "Undo" });
            bar.Add(new ToolbarButton(PerformRedo) { text = "Redo" });
            bar.Add(new ToolbarButton(() => _graphView?.FitToView()) { text = "Fit to View" });
            bar.Add(new ToolbarButton(() => _graphView?.AutoArrange()) { text = "Auto Arrange" });
            bar.Add(new ToolbarButton(ValidateCurrentGraph) { text = "Validate" });

            var runBtn = new ToolbarButton(RunUnifiedWorkflow) { text = "Run Workflow" };
            runBtn.style.unityFontStyleAndWeight = FontStyle.Bold;
            bar.Add(runBtn);
            bar.Add(new ToolbarButton(StopWorkflowExecution) { text = "Stop" });
            bar.Add(new ToolbarButton(ResetWorkflowExecution) { text = "Reset" });

            var advToggle = new ToolbarToggle { text = "Advanced Mode", value = _advancedMode };
            advToggle.RegisterValueChangedCallback(e => { _advancedMode = e.newValue; RefreshInspector(); });
            bar.Add(advToggle);

            if (_advancedMode)
            {
                bar.Add(new ToolbarButton(OpenNativeProcessEditor) { text = "Open Process Editor" });
            }
            return bar;
        }

        private VisualElement BuildWelcomeView()
        {
            var scroll = new ScrollView { style = { flexGrow = 1, paddingLeft = 24, paddingRight = 24, paddingTop = 20 } };
            var title = new Label("XR AI Visual Workflow Studio") { style = { fontSize = 22, unityFontStyleAndWeight = FontStyle.Bold, marginBottom = 4 } };
            scroll.Add(title);
            scroll.Add(new Label("Create, configure, validate, and run AI-powered VR Builder workflows with zero C# boilerplate.") { style = { marginBottom = 16 } });

            scroll.Add(new Label("Create a New Workflow") { style = { fontSize = 15, unityFontStyleAndWeight = FontStyle.Bold, marginBottom = 8 } });

            var grid = new VisualElement { style = { flexDirection = FlexDirection.Row, flexWrap = Wrap.Wrap } };
            AddWelcomeCard(grid, "AI Chat Assistant", "Simple Q&A assistant using Ollama, OpenAI-compatible, REST, or Mock.", WelcomePresetKind.AiChatAssistant);
            AddWelcomeCard(grid, "Knowledge Assistant", "Grounded Q&A with evidence retrieval and citation validation.", WelcomePresetKind.KnowledgeAssistant);
            AddWelcomeCard(grid, "Context-Aware AI", "Captures SemanticSceneObject state before querying the AI.", WelcomePresetKind.ContextAwareAi);
            AddWelcomeCard(grid, "AI Guided Training", "Full procedure: Context -> Grounded AI -> Action Guardrails -> Observed State.", WelcomePresetKind.AiGuidedTraining);
            AddWelcomeCard(grid, "Voice Assistant (TTS Output)", "Speaks AI answers via AudioSource (live mic STT not included).", WelcomePresetKind.VoiceAssistant);
            AddWelcomeCard(grid, "Custom Workflow", "Start with an empty canvas and drag components manually.", WelcomePresetKind.CustomWorkflow);
            scroll.Add(grid);

            scroll.Add(new Label("Sample Workflows & Quick Start") { style = { fontSize = 15, unityFontStyleAndWeight = FontStyle.Bold, marginTop = 18, marginBottom = 6 } });
            var row = new VisualElement { style = { flexDirection = FlexDirection.Row } };
            row.Add(new Button(() => OpenWithGraph(VisualWorkflowTemplates.CreateEquipmentSampleWorkflow())) { text = "Open Equipment Sample Workflow" });
            row.Add(new Button(() => OpenWithGraph(VisualWorkflowTemplates.CreatePrinterSampleWorkflow())) { text = "Open Printer Sample Workflow" });
            row.Add(new Button(() => EditorApplication.ExecuteMenuItem("Tools/XR AI Toolkit/Configuration & Diagnostics")) { text = "Open Configuration & Docs" });
            scroll.Add(row);

            string recent = EditorPrefs.GetString("XRAI.Studio.LastWorkflowPath", string.Empty);
            if (!string.IsNullOrEmpty(recent) && File.Exists(recent))
            {
                scroll.Add(new Button(() => OpenWithGraph(WorkflowGraph.FromJson(File.ReadAllText(recent)), recent)) { text = $"Reopen Recent: {Path.GetFileName(recent)}", style = { marginTop = 8, width = 320 } });
            }

            return scroll;
        }

        private void AddWelcomeCard(VisualElement parent, string title, string desc, WelcomePresetKind kind)
        {
            var card = new VisualElement
            {
                style =
                {
                    width = 320,
                    marginRight = 12,
                    marginBottom = 12,
                    paddingLeft = 12,
                    paddingRight = 12,
                    paddingTop = 10,
                    paddingBottom = 10,
                    backgroundColor = new Color(0.22f, 0.22f, 0.24f),
                    borderTopLeftRadius = 6,
                    borderTopRightRadius = 6,
                    borderBottomLeftRadius = 6,
                    borderBottomRightRadius = 6
                }
            };
            card.Add(new Label(title) { style = { unityFontStyleAndWeight = FontStyle.Bold, fontSize = 13, marginBottom = 4 } });
            var d = new Label(desc) { style = { whiteSpace = WhiteSpace.Normal, marginBottom = 8, flexGrow = 1 } };
            card.Add(d);
            card.Add(new Button(() =>
            {
                _wizardPreset = kind;
                _wizardStep = 1;
                _wizardConnStatus = "Not tested yet.";
                if (kind == WelcomePresetKind.CustomWorkflow)
                {
                    SetGraph(WorkflowStudioUxHelpers.CreatePreset(kind));
                    SwitchTab(WorkspaceTab.Workflows);
                }
                else
                {
                    SwitchTab(WorkspaceTab.Wizard);
                }
            }) { text = kind == WelcomePresetKind.CustomWorkflow ? "Open Blank Canvas" : "Start Guided Setup" });
            parent.Add(card);
        }

        private VisualElement BuildGuidedWizardView()
        {
            var box = new ScrollView { style = { flexGrow = 1, paddingLeft = 30, paddingRight = 30, paddingTop = 20 } };
            box.Add(new Label($"Guided Workflow Wizard — {_wizardPreset} (Step {_wizardStep} of 4)") { style = { fontSize = 18, unityFontStyleAndWeight = FontStyle.Bold, marginBottom = 12 } });

            if (_wizardStep == 1)
            {
                box.Add(new Label("Step 1: Select AI Provider") { style = { unityFontStyleAndWeight = FontStyle.Bold, marginBottom = 6 } });
                var modes = new List<string> { "ollama", "mock", "openai_compatible", "rest" };
                var pop = new PopupField<string>("Provider", modes, modes.Contains(_wizardProviderMode) ? _wizardProviderMode : "ollama");
                pop.RegisterValueChangedCallback(e => _wizardProviderMode = e.newValue);
                box.Add(pop);
            }
            else if (_wizardStep == 2)
            {
                box.Add(new Label("Step 2: Discover Model & Verify Connection") { style = { unityFontStyleAndWeight = FontStyle.Bold, marginBottom = 6 } });
                if (_wizardProviderMode == "ollama" || _wizardProviderMode == "openai_compatible")
                {
                    var mField = new TextField("Model") { value = _wizardModel };
                    mField.RegisterValueChangedCallback(e => _wizardModel = e.newValue);
                    box.Add(mField);
                    if (_discoveredModels.Count > 0)
                    {
                        var pick = new PopupField<string>("Installed Models", _discoveredModels, _discoveredModels.Contains(_wizardModel) ? _wizardModel : _discoveredModels[0]);
                        pick.RegisterValueChangedCallback(e => { _wizardModel = e.newValue; RenderCurrentView(); });
                        box.Add(pick);
                    }
                    box.Add(new Button(async () =>
                    {
                        var opts = new LlmGenerationOptions
                        {
                            ProviderKind = _wizardProviderMode == "ollama" ? LlmProviderKind.Ollama : LlmProviderKind.OpenAiCompatible,
                            EndpointUrl = _wizardProviderMode == "ollama" ? "http://127.0.0.1:11434" : "http://127.0.0.1:8000",
                            Model = _wizardModel
                        };
                        LlmModelDiscoveryResult disc = await new OllamaLlmProvider(opts).DiscoverModelsAsync();
                        if (disc.Success)
                        {
                            _discoveredModels = disc.Models;
                            if (_discoveredModels.Count > 0 && !_discoveredModels.Contains(_wizardModel)) _wizardModel = _discoveredModels[0];
                            _wizardConnStatus = $"Discovered {_discoveredModels.Count} models ({disc.LatencyMs:F0}ms).";
                        }
                        else
                        {
                            _wizardConnStatus = $"Discovery failed: {disc.ErrorMessage}";
                        }
                        RenderCurrentView();
                    }) { text = "Discover Installed Models", style = { width = 200, marginTop = 6 } });
                }
                box.Add(new Button(async () =>
                {
                    var opts = new LlmGenerationOptions
                    {
                        ProviderKind = _wizardProviderMode switch
                        {
                            "ollama" => LlmProviderKind.Ollama,
                            "openai_compatible" => LlmProviderKind.OpenAiCompatible,
                            "rest" => LlmProviderKind.GenericRest,
                            _ => LlmProviderKind.Mock
                        },
                        EndpointUrl = _wizardProviderMode == "ollama" ? "http://127.0.0.1:11434" : "http://127.0.0.1:8000/api/v1/assistant/query",
                        Model = _wizardModel
                    };
                    ConnectionTestReport rep = await ProviderConnectionTester.TestLlmAsync(opts);
                    _wizardConnStatus = $"Status={rep.Status} | Valid={rep.ValidAiResponseSucceeded} | Latency={rep.LatencyMs:F0}ms {rep.ErrorMessage}";
                    RenderCurrentView();
                }) { text = "Verify Connection", style = { width = 200, marginTop = 6 } });
                box.Add(new HelpBox(_wizardConnStatus, HelpBoxMessageType.Info));
            }
            else if (_wizardStep == 3)
            {
                box.Add(new Label("Step 3: Configure Assistant Instructions") { style = { unityFontStyleAndWeight = FontStyle.Bold, marginBottom = 6 } });
                var instr = new TextField("Assistant Instructions") { value = _wizardInstructions, multiline = true };
                instr.RegisterValueChangedCallback(e => _wizardInstructions = e.newValue);
                box.Add(instr);
            }
            else if (_wizardStep == 4)
            {
                box.Add(new Label("Step 4: Create & Open Workflow") { style = { unityFontStyleAndWeight = FontStyle.Bold, marginBottom = 6 } });
                if (!RuntimeConfigurator.Exists)
                {
                    box.Add(new HelpBox("No RuntimeConfigurator in active scene. It will be added automatically on confirmation when generating the VR Builder process.", HelpBoxMessageType.Warning));
                }
                box.Add(new Button(() =>
                {
                    WorkflowGraph g = WorkflowStudioUxHelpers.CreatePreset(_wizardPreset);
                    foreach (WorkflowNode n in g.Nodes.Where(n => n.NodeType == "ask_ai" || n.NodeType == "grounded_guidance"))
                    {
                        n.ProviderMode = _wizardProviderMode;
                        n.Model = _wizardModel;
                        n.SystemPrompt = _wizardInstructions;
                        if (_wizardProviderMode == "ollama") n.EndpointUrl = "http://127.0.0.1:11434";
                    }
                    SetGraph(g);
                    SwitchTab(WorkspaceTab.Workflows);
                    SetStatus($"Created '{g.WorkflowName}' with {_wizardProviderMode} ({_wizardModel}). Click 'Run Workflow' to execute.");
                }) { text = "Create Workflow", style = { height = 32, width = 220 } });
            }

            var nav = new VisualElement { style = { flexDirection = FlexDirection.Row, marginTop = 18 } };
            if (_wizardStep > 1) nav.Add(new Button(() => { _wizardStep--; RenderCurrentView(); }) { text = "< Back", style = { width = 100 } });
            if (_wizardStep < 4) nav.Add(new Button(() => { _wizardStep++; RenderCurrentView(); }) { text = "Next >", style = { width = 100 } });
            nav.Add(new Button(() => SwitchTab(WorkspaceTab.Overview)) { text = "Cancel", style = { width = 100, marginLeft = 12 } });
            box.Add(nav);
            return box;
        }

        private VisualElement BuildLeftLibraryPanel()
        {
            var panel = new VisualElement { style = { width = 230, borderRightWidth = 1, borderRightColor = new Color(0.1f, 0.1f, 0.1f), paddingLeft = 6, paddingRight = 6, paddingTop = 6 } };
            panel.Add(new Label("Component Library") { style = { unityFontStyleAndWeight = FontStyle.Bold, marginBottom = 4 } });

            var search = new ToolbarSearchField();
            search.RegisterValueChangedCallback(evt => { _searchQuery = evt.newValue; PopulateNodeLibrary(); });
            panel.Add(search);

            _libraryList = new ScrollView { style = { flexGrow = 1, marginTop = 4 } };
            panel.Add(_libraryList);
            PopulateNodeLibrary();
            return panel;
        }

        private void PopulateNodeLibrary()
        {
            if (_libraryList == null) return;
            _libraryList.Clear();

            IReadOnlyList<NodeDefinition> filtered = NodeRegistry.Search(_searchQuery);
            foreach (NodeCategory cat in Enum.GetValues(typeof(NodeCategory)))
            {
                List<NodeDefinition> items = filtered.Where(d => d.Category == cat).ToList();
                if (items.Count == 0) continue;

                var header = new Label($"{WorkflowStudioUxHelpers.GetCategoryIcon(cat)} {cat}") { style = { unityFontStyleAndWeight = FontStyle.Bold, marginTop = 6, marginBottom = 2 } };
                _libraryList.Add(header);

                foreach (NodeDefinition def in items)
                {
                    var item = new Button(() =>
                    {
                        _selectedNode = _graphView?.CreateNodeAt(def.TypeId, new Vector2(180, 140));
                        RefreshInspector();
                    })
                    {
                        text = def.DisplayName,
                        tooltip = def.Description + " (Drag onto canvas or click to add)"
                    };
                    item.style.unityTextAlign = TextAnchor.MiddleLeft;
                    item.RegisterCallback<MouseDownEvent>(evt =>
                    {
                        if (evt.button == 0)
                        {
                            DragAndDrop.PrepareStartDrag();
                            DragAndDrop.SetGenericData("XRAI_NODE_TYPE", def.TypeId);
                            DragAndDrop.StartDrag(def.DisplayName);
                        }
                    });
                    _libraryList.Add(item);
                }
            }
        }

        private VisualElement BuildCenterCanvasPanel()
        {
            _graphView = new VisualWorkflowGraphView { style = { flexGrow = 1 } };
            _graphView.NodeSelected += node => { _selectedNode = node; RefreshInspector(); };
            _graphView.GraphMutated += () => { RecordUndoSnapshot(); RefreshInspector(); };
            return _graphView;
        }

        private VisualElement BuildRightInspectorPanel()
        {
            var panel = new VisualElement { style = { width = 340, borderLeftWidth = 1, borderLeftColor = new Color(0.1f, 0.1f, 0.1f), paddingLeft = 8, paddingRight = 8, paddingTop = 6 } };
            panel.Add(new Label(_advancedMode ? "Configuration (Advanced Mode)" : "Configuration (Simple Mode)") { style = { unityFontStyleAndWeight = FontStyle.Bold, marginBottom = 4 } });
            _inspectorContainer = new ScrollView { style = { flexGrow = 1 } };
            panel.Add(_inspectorContainer);
            return panel;
        }

        private void RefreshInspector()
        {
            if (_inspectorContainer == null) return;
            _inspectorContainer.Clear();

            if (_advancedMode)
            {
                AddTextField("Workflow Name", _graph.WorkflowName, v => _graph.WorkflowName = v);
                AddTextField("VR Builder Process", _graph.ProcessName, v => _graph.ProcessName = v);
            }

            if (_selectedNode != null)
            {
                HashSet<string> visible = WorkflowStudioUxHelpers.GetVisibleFieldsForNode(_selectedNode.NodeType, _advancedMode);
                _inspectorContainer.Add(new Label($"{_selectedNode.Title}") { style = { unityFontStyleAndWeight = FontStyle.Bold, marginTop = 4, marginBottom = 4 } });

                if (visible.Contains("Title")) AddTextField("Title", _selectedNode.Title, v => { _selectedNode.Title = v; _graphView.LoadGraph(_graph); });
                if (visible.Contains("SessionId")) AddTextField("Session ID", _selectedNode.SessionId, v => _selectedNode.SessionId = v);
                if (visible.Contains("Question")) AddTextField("Question", _selectedNode.Question, v => _selectedNode.Question = v);

                if (visible.Contains("ProviderMode"))
                {
                    if (_profileBundle != null && _profileBundle.LlmProfiles.Count > 0)
                    {
                        List<string> pNames = _profileBundle.LlmProfiles.Select(p => p.Name).ToList();
                        int idx = Mathf.Max(0, _profileBundle.LlmProfiles.FindIndex(p => p.ProfileId == _selectedNode.LlmProfileId));
                        var profPop = new PopupField<string>("Saved LLM Profile", pNames, pNames[idx]);
                        profPop.RegisterValueChangedCallback(e =>
                        {
                            LlmProfile chosen = _profileBundle.LlmProfiles[pNames.IndexOf(e.newValue)];
                            ToolkitProfileStore.ApplyLlmProfileToNode(chosen, _selectedNode);
                            RefreshInspector();
                            RecordUndoSnapshot();
                        });
                        _inspectorContainer.Add(profPop);
                    }
                    var modes = new List<string> { "mock", "rest", "ollama", "openai_compatible" };
                    string curMode = modes.Contains(_selectedNode.ProviderMode) ? _selectedNode.ProviderMode : "mock";
                    var mode = new PopupField<string>("Provider", modes, curMode);
                    mode.RegisterValueChangedCallback(e => { _selectedNode.ProviderMode = e.newValue; RefreshInspector(); RecordUndoSnapshot(); });
                    _inspectorContainer.Add(mode);
                }
                if (visible.Contains("Model"))
                {
                    AddTextField("Model", _selectedNode.Model, v => _selectedNode.Model = v);
                    if (_discoveredModels.Count > 0)
                    {
                        var pick = new PopupField<string>("Installed", _discoveredModels, _discoveredModels.Contains(_selectedNode.Model) ? _selectedNode.Model : _discoveredModels[0]);
                        pick.RegisterValueChangedCallback(e => { _selectedNode.Model = e.newValue; RefreshInspector(); RecordUndoSnapshot(); });
                        _inspectorContainer.Add(pick);
                    }
                    if (_selectedNode.ProviderMode == "ollama" || _selectedNode.ProviderMode == "openai_compatible")
                    {
                        _inspectorContainer.Add(new Button(DiscoverModelsAsync) { text = "Discover Models" });
                    }
                }
                if (visible.Contains("SystemPrompt")) AddTextField("Assistant Instructions", _selectedNode.SystemPrompt, v => _selectedNode.SystemPrompt = v);
                if (visible.Contains("EndpointUrl")) AddTextField("Endpoint URL", _selectedNode.EndpointUrl, v => _selectedNode.EndpointUrl = v);
                if (visible.Contains("BearerEnvVarName")) AddTextField("Bearer Env Var", _selectedNode.BearerEnvVarName, v => _selectedNode.BearerEnvVarName = v);
                if (visible.Contains("Temperature"))
                {
                    var temp = new Slider("Temperature", 0f, 1f) { value = _selectedNode.Temperature, showInputField = true };
                    temp.RegisterValueChangedCallback(e => { _selectedNode.Temperature = e.newValue; RecordUndoSnapshot(); });
                    _inspectorContainer.Add(temp);
                }
                if (visible.Contains("MaxTokens"))
                {
                    var mt = new IntegerField("Max Tokens") { value = _selectedNode.MaxTokens };
                    mt.RegisterValueChangedCallback(e => { _selectedNode.MaxTokens = Mathf.Max(16, e.newValue); RecordUndoSnapshot(); });
                    _inspectorContainer.Add(mt);
                }
                if (visible.Contains("KnowledgeBaseId")) AddTextField("Knowledge Base ID", _selectedNode.KnowledgeBaseId, v => _selectedNode.KnowledgeBaseId = v);
                if (visible.Contains("TopK"))
                {
                    var tk = new IntegerField("Top-K") { value = _selectedNode.TopK };
                    tk.RegisterValueChangedCallback(e => { _selectedNode.TopK = Mathf.Max(1, e.newValue); RecordUndoSnapshot(); });
                    _inspectorContainer.Add(tk);
                }
                if (visible.Contains("BindSceneObject"))
                {
                    var objDrop = new ObjectField("Scene Object") { objectType = typeof(GameObject), allowSceneObjects = true };
                    objDrop.RegisterValueChangedCallback(evt =>
                    {
                        if (evt.newValue is GameObject go)
                        {
                            SemanticSceneObject sem = go.GetComponent<SemanticSceneObject>();
                            _selectedNode.TargetObjectId = sem != null ? sem.SemanticId : go.name;
                            RefreshInspector();
                            RecordUndoSnapshot();
                        }
                    });
                    _inspectorContainer.Add(objDrop);
                }
                if (visible.Contains("TargetObjectId")) AddTextField("Target Object ID", _selectedNode.TargetObjectId, v => _selectedNode.TargetObjectId = v);
                if (visible.Contains("EvaluationProfileId")) AddTextField("Evaluation Profile", _selectedNode.EvaluationProfileId, v => _selectedNode.EvaluationProfileId = v);
                if (visible.Contains("ProposedActionId")) AddTextField("Allowed Action ID", _selectedNode.ProposedActionId, v => _selectedNode.ProposedActionId = v);
                if (visible.Contains("ObservedStateKey")) AddTextField("State Key", _selectedNode.ObservedStateKey, v => _selectedNode.ObservedStateKey = v);
                if (visible.Contains("ObservedStateExpectedValue")) AddTextField("Expected Value", _selectedNode.ObservedStateExpectedValue, v => _selectedNode.ObservedStateExpectedValue = v);
                if (visible.Contains("VoiceLanguage")) AddTextField("Language", _selectedNode.VoiceLanguage, v => _selectedNode.VoiceLanguage = v);
                if (visible.Contains("BindAudioSource"))
                {
                    var af = new ObjectField("AudioSource") { objectType = typeof(AudioSource), allowSceneObjects = true };
                    af.RegisterValueChangedCallback(evt => { if (evt.newValue is AudioSource src) { _selectedNode.AudioBindingName = src.gameObject.name; RecordUndoSnapshot(); } });
                    _inspectorContainer.Add(af);
                }

                if (visible.Contains("TestModel")) _inspectorContainer.Add(new Button(TestSelectedAiNodeAsync) { text = "Test Model" });
                if (visible.Contains("TestRetrieval")) _inspectorContainer.Add(new Button(RunRagPlaygroundAsync) { text = "Test Retrieval" });
                if (visible.Contains("PreviewContext")) _inspectorContainer.Add(new Button(PreviewContextSnapshot) { text = "Preview Context" });

                // Connection suggestions
                IReadOnlyList<string> suggestions = WorkflowStudioUxHelpers.GetSuggestedNextNodeTypes(_selectedNode.NodeType);
                if (suggestions.Count > 0)
                {
                    _inspectorContainer.Add(new Label("Suggested Next Components") { style = { unityFontStyleAndWeight = FontStyle.Bold, marginTop = 10 } });
                    foreach (string nextType in suggestions)
                    {
                        NodeDefinition nd = NodeRegistry.GetByType(nextType);
                        if (nd == null) continue;
                        _inspectorContainer.Add(new Button(() =>
                        {
                            WorkflowNode added = _graphView.CreateNodeAt(nextType, new Vector2(_selectedNode.PositionX + 340f, _selectedNode.PositionY));
                            string outPort = NodeRegistry.GetByType(_selectedNode.NodeType)?.Ports.FirstOrDefault(p => p.Direction == PortDirection.Output)?.PortId ?? "out";
                            _graph.Edges.Add(new WorkflowEdge { FromNodeId = _selectedNode.NodeId, FromPortId = outPort, ToNodeId = added.NodeId, ToPortId = "in" });
                            _selectedNode = added;
                            _graphView.LoadGraph(_graph);
                            RecordUndoSnapshot();
                            RefreshInspector();
                        }) { text = $"+ Connect {nd.DisplayName}" });
                    }
                }
            }
            else
            {
                _inspectorContainer.Add(new HelpBox("Select a node to configure it, or click Run Workflow to execute.", HelpBoxMessageType.Info));
            }

            // Execution / Playground Panel
            DrawExecutionPanel();
        }

        private void DrawExecutionPanel()
        {
            _inspectorContainer.Add(new Label("Execution & Results") { style = { unityFontStyleAndWeight = FontStyle.Bold, marginTop = 12 } });
            string sid = _graph.Nodes.Select(n => n.SessionId).FirstOrDefault(s => !string.IsNullOrWhiteSpace(s)) ?? "sess-visual-1";
            string stepName = _runningProcess?.Data?.FirstChapter?.Data?.Current?.Data?.Name ?? (_isExecutingWorkflow ? "Starting" : "Idle");
            _inspectorContainer.Add(new Label($"Current Step: {stepName}"));

            if (AiSessionManager.TryGetSession(sid, out AiSessionContext sess) && sess.LastResponse != null)
            {
                _inspectorContainer.Add(new Label($"Status: {sess.LastStatus} ({sess.LastResponse.ResponseOrigin})"));
                _inspectorContainer.Add(new Label($"Latency: {sess.LastResponse.LatencyMs:F1}ms | Citations: {sess.LastResponse.Citations?.Count ?? 0}"));
                var ansBox = new TextField("Model Response") { value = sess.LastResponse.Answer ?? sess.LastResponse.Error?.Message ?? string.Empty, multiline = true, isReadOnly = true };
                ansBox.style.whiteSpace = WhiteSpace.Normal;
                _inspectorContainer.Add(ansBox);
            }

            if (!string.IsNullOrEmpty(_playgroundOutput))
            {
                var outBox = new TextField { value = _playgroundOutput, multiline = true, isReadOnly = true };
                outBox.style.whiteSpace = WhiteSpace.Normal;
                _inspectorContainer.Add(outBox);
            }
        }

        private void RunUnifiedWorkflow()
        {
            WorkflowValidationReport val = WorkflowValidator.Validate(_graph);
            if (!val.IsValid)
            {
                SetStatus("Cannot run workflow: " + string.Join(" | ", val.Errors));
                return;
            }

            if (!RuntimeConfigurator.Exists)
            {
                if (!EditorUtility.DisplayDialog("Scene Setup Required", "Add RuntimeConfigurator to the active scene so the generated VR Builder process can run?", "Add & Run", "Cancel"))
                {
                    return;
                }
                new GameObject("PROCESS_CONFIGURATION").AddComponent<RuntimeConfigurator>();
            }

            bool allowOverwrite = true;
            if (ProcessAssetUtils.DoesProcessAssetExist(_graph.ProcessName))
            {
                allowOverwrite = EditorUtility.DisplayDialog("Update Process?", $"Update existing VR Builder process '{_graph.ProcessName}'?", "Update & Run", "Cancel");
                if (!allowOverwrite) return;
            }

            WorkflowCompilationResult comp = WorkflowCompiler.Compile(_graph, saveToAssets: true, allowOverwrite: allowOverwrite);
            if (!comp.Success)
            {
                SetStatus("Compilation failed: " + string.Join(" | ", comp.Errors));
                return;
            }

            StopWorkflowExecution();
            _runningProcess = comp.Process;
            _chapterActivated = false;
            _executionTicks = 0;
            _isExecutingWorkflow = true;
            _runningProcess.LifeCycle.Activate();
            EditorApplication.update += TickRunningWorkflow;
            SetStatus($"Running compiled VR Builder process '{_runningProcess.Data.Name}'...");
            RefreshInspector();
        }

        private void TickRunningWorkflow()
        {
            if (!_isExecutingWorkflow || _runningProcess == null)
            {
                EditorApplication.update -= TickRunningWorkflow;
                return;
            }

            _runningProcess.Update();
            if (_runningProcess.Data.FirstChapter.LifeCycle.Stage != Stage.Inactive)
            {
                _chapterActivated = true;
            }

            _executionTicks++;
            if (_runningProcess.LifeCycle.Stage == Stage.Inactive ||
                (_chapterActivated && _runningProcess.Data.FirstChapter.LifeCycle.Stage == Stage.Inactive) ||
                _executionTicks > 1800)
            {
                _isExecutingWorkflow = false;
                EditorApplication.update -= TickRunningWorkflow;
                SetStatus($"Workflow execution finished ({_executionTicks} updates).");
                RefreshInspector();
            }
        }

        private void StopWorkflowExecution()
        {
            _inferenceCts?.Cancel();
            if (_isExecutingWorkflow)
            {
                _isExecutingWorkflow = false;
                EditorApplication.update -= TickRunningWorkflow;
                SetStatus("Workflow execution stopped.");
                RefreshInspector();
            }
        }

        private void ResetWorkflowExecution()
        {
            StopWorkflowExecution();
            _runningProcess = null;
            _playgroundOutput = string.Empty;
            string sid = _graph.Nodes.Select(n => n.SessionId).FirstOrDefault(s => !string.IsNullOrWhiteSpace(s)) ?? "sess-visual-1";
            AiSessionManager.ResetSession(sid);
            _graphView?.HighlightNodes(null, null, null);
            SetStatus("Workflow execution reset.");
            RefreshInspector();
        }

        private void PreviewContextSnapshot()
        {
            var cm = new ContextManager();
            XrContextSnapshot snap = cm.CaptureContext(_selectedNode.SessionId, _graph.ProcessName, _selectedNode.Title);
            _playgroundOutput = Newtonsoft.Json.JsonConvert.SerializeObject(snap, Newtonsoft.Json.Formatting.Indented);
            RefreshInspector();
        }

        private void AddTextField(string label, string initial, Action<string> setter)
        {
            var tf = new TextField(label) { value = initial ?? string.Empty };
            tf.RegisterValueChangedCallback(evt => { setter(evt.newValue); RecordUndoSnapshot(); });
            _inspectorContainer.Add(tf);
        }

        private void SetGraph(WorkflowGraph graph, string filePath = "")
        {
            _graph = graph ?? new WorkflowGraph();
            _currentFilePath = filePath;
            _selectedNode = null;
            _undoStack.Clear();
            _redoStack.Clear();
            _lastSnapshotJson = _graph.ToJson();
            _graphView?.LoadGraph(_graph);
            RefreshInspector();
            SetStatus($"Loaded workflow '{_graph.WorkflowName}'.");
        }

        private void RecordUndoSnapshot()
        {
            if (_graph == null) return;
            string current = _graph.ToJson();
            if (current == _lastSnapshotJson) return;
            _undoStack.Push(_lastSnapshotJson);
            _redoStack.Clear();
            _lastSnapshotJson = current;
        }

        private void PerformUndo()
        {
            if (_undoStack.Count == 0) return;
            _redoStack.Push(_lastSnapshotJson);
            _lastSnapshotJson = _undoStack.Pop();
            _graph = WorkflowGraph.FromJson(_lastSnapshotJson);
            _selectedNode = null;
            _graphView?.LoadGraph(_graph);
            RefreshInspector();
            SetStatus("Undo applied.");
        }

        private void PerformRedo()
        {
            if (_redoStack.Count == 0) return;
            _undoStack.Push(_lastSnapshotJson);
            _lastSnapshotJson = _redoStack.Pop();
            _graph = WorkflowGraph.FromJson(_lastSnapshotJson);
            _selectedNode = null;
            _graphView?.LoadGraph(_graph);
            RefreshInspector();
            SetStatus("Redo applied.");
        }

        private void OpenWorkflowFile()
        {
            string path = EditorUtility.OpenFilePanel("Open XR AI Visual Workflow", Application.dataPath, "json");
            if (string.IsNullOrEmpty(path)) return;
            EditorPrefs.SetString("XRAI.Studio.LastWorkflowPath", path);
            OpenWithGraph(WorkflowGraph.FromJson(File.ReadAllText(path)), path);
        }

        private void SaveWorkflowFile()
        {
            string path = string.IsNullOrEmpty(_currentFilePath)
                ? EditorUtility.SaveFilePanel("Save XR AI Visual Workflow", Application.dataPath, _graph.WorkflowName, "xraiworkflow.json")
                : _currentFilePath;
            if (string.IsNullOrEmpty(path)) return;
            File.WriteAllText(path, _graph.ToJson());
            _currentFilePath = path;
            EditorPrefs.SetString("XRAI.Studio.LastWorkflowPath", path);
            AssetDatabase.Refresh();
            SetStatus($"Saved workflow to '{path}'.");
        }

        private void ValidateCurrentGraph()
        {
            WorkflowValidationReport rep = WorkflowValidator.Validate(_graph);
            SetStatus(rep.IsValid
                ? $"Validation PASSED ({_graph.Nodes.Count} nodes, {_graph.Edges.Count} edges)."
                : "Validation FAILED: " + string.Join(" | ", rep.Errors));
        }

        private void OpenNativeProcessEditor()
        {
            if (!RuntimeConfigurator.Exists)
            {
                SetStatus("Add a RuntimeConfigurator to open the VR Builder Process Editor.");
                return;
            }
            if (ProcessAssetUtils.DoesProcessAssetExist(_graph.ProcessName))
            {
                GlobalEditorHandler.SetCurrentProcess(_graph.ProcessName);
            }
            GlobalEditorHandler.StartEditingProcess();
        }

        private async void TestSelectedAiNodeAsync()
        {
            if (_selectedNode == null) return;
            _inferenceCts?.Cancel();
            _inferenceCts = new CancellationTokenSource();
            var opts = new LlmGenerationOptions
            {
                ProviderKind = _selectedNode.ProviderMode switch
                {
                    "ollama" => LlmProviderKind.Ollama,
                    "openai_compatible" => LlmProviderKind.OpenAiCompatible,
                    "rest" => LlmProviderKind.GenericRest,
                    _ => LlmProviderKind.Mock
                },
                EndpointUrl = _selectedNode.EndpointUrl,
                Model = _selectedNode.Model,
                Temperature = _selectedNode.Temperature,
                MaxTokens = _selectedNode.MaxTokens,
                SystemPrompt = _selectedNode.SystemPrompt,
                TimeoutSeconds = _selectedNode.TimeoutSeconds,
                StructuredJsonOutput = _selectedNode.StructuredJsonOutput,
                BearerEnvVarName = _selectedNode.BearerEnvVarName
            };
            ConnectionTestReport rep = await ProviderConnectionTester.TestLlmAsync(opts, _selectedNode.KnowledgeBaseId, _selectedNode.Question, cancellationToken: _inferenceCts.Token);
            _playgroundOutput = $"Mode={rep.ProviderMode} | Status={rep.Status} | Valid={rep.ValidAiResponseSucceeded} | Latency={rep.LatencyMs:F1}ms\n{rep.ErrorMessage}";
            SetStatus($"Test Model ({rep.ProviderMode}): {rep.Status} ({rep.LatencyMs:F1}ms)");
            RefreshInspector();
        }

        private async void DiscoverModelsAsync()
        {
            if (_selectedNode == null) return;
            var opts = new LlmGenerationOptions { EndpointUrl = _selectedNode.EndpointUrl, TimeoutSeconds = _selectedNode.TimeoutSeconds, BearerEnvVarName = _selectedNode.BearerEnvVarName };
            ILlmModelDiscoveryProvider disc = _selectedNode.ProviderMode == "openai_compatible"
                ? (ILlmModelDiscoveryProvider)new OpenAiCompatibleLlmProvider(opts, new EnvironmentCredentialProvider(_selectedNode.BearerEnvVarName))
                : new OllamaLlmProvider(opts);

            LlmModelDiscoveryResult res = await disc.DiscoverModelsAsync();
            if (res.Success)
            {
                _discoveredModels = res.Models;
                if (_discoveredModels.Count > 0 && string.IsNullOrWhiteSpace(_selectedNode.Model)) _selectedNode.Model = _discoveredModels[0];
                _playgroundOutput = $"Discovered {_discoveredModels.Count} models ({res.LatencyMs:F1}ms):\n" + string.Join("\n", _discoveredModels);
            }
            else
            {
                _playgroundOutput = $"Discovery failed: {res.ErrorMessage}";
            }
            RefreshInspector();
        }

        private async void RunRagPlaygroundAsync()
        {
            if (_selectedNode == null) return;
            IKnowledgeProvider kp = AiToolkitRuntimeRegistry.KnowledgeProvider;
            if (kp == null || !kp.SupportsDirectRetrieval)
            {
                _playgroundOutput = "No direct IKnowledgeProvider active (using combined backend or sample InMemoryKnowledgeProvider).";
                RefreshInspector();
                return;
            }
            KnowledgeRetrievalResult res = await kp.RetrieveAsync(new KnowledgeQuery { KnowledgeBaseId = _selectedNode.KnowledgeBaseId, QueryText = _selectedNode.Question, TopK = _selectedNode.TopK }, CancellationToken.None);
            _playgroundOutput = $"Chunks={res.Evidence.Count}\n" + string.Join("\n", res.Evidence.Select(e => $"- [{e.ChunkId}] {e.SourceTitle}: {e.Content}"));
            RefreshInspector();
        }

        private void SetStatus(string msg)
        {
            if (_statusLabel != null) _statusLabel.text = msg;
        }
    }
}
