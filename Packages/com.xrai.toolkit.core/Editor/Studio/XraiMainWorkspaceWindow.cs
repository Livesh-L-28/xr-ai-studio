using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using XRAI.Toolkit.Runtime;
using XRAI.Toolkit.Runtime.Workflow;

namespace XRAI.Toolkit.Studio.Editor
{
    public sealed class XraiMainWorkspaceWindow : EditorWindow
    {
        private enum BottomTab { Playground, ExecutionTrace, Knowledge, SceneContext, Memory, RawResponse, Console }

        private const string PrefLastWorkflowJson = "XRAI_V2_LastWorkflowJson";
        private const string PrefLastWorkflowPath = "XRAI_V2_LastWorkflowPath";

        private WorkflowGraph _graph;
        private WorkflowNode _selectedNode;
        private string _currentFilePath = string.Empty;
        private string _searchQuery = string.Empty;
        private BottomTab _activeBottomTab = BottomTab.Playground;
        private bool _bottomCollapsed = false;
        private bool _isExecuting = false;
        private CancellationTokenSource _runCts;

        private readonly Stack<string> _undoStack = new Stack<string>();
        private readonly Stack<string> _redoStack = new Stack<string>();
        private string _lastSnapshot = string.Empty;

        private readonly List<WorkflowTraceEntry> _traces = new List<WorkflowTraceEntry>();
        private WorkflowExecutionResult _lastExecutionResult;

        private sealed class PlaygroundMessage
        {
            public string RunToken;
            public bool IsUser;
            public bool IsError;
            public string AuthorLabel;
            public string ProviderModelLabel;
            public string Text;
            public double LatencyMs;
        }

        private readonly List<PlaygroundMessage> _messages = new List<PlaygroundMessage>();
        private string _playgroundPrompt = string.Empty;
        private string _executionStatusText = "Ready";
        private string _activeRunToken = string.Empty;

        // UI Elements
        private VisualElement _leftPanel;
        private VisualElement _rightPanel;
        private VisualElement _bottomPanel;
        private VisualElement _bottomBody;
        private VisualElement _canvasWrap;
        private Label _emptyCanvasHint;
        private ScrollView _libraryScroll;
        private TextField _workflowNameField;
        private Button _runBtn;
        private Button _stopBtn;
        private Button _collapseBtn;
        private Button _tabPlaygroundBtn;
        private Button _tabTraceBtn;
        private Button _tabKnowledgeBtn;
        private Button _tabContextBtn;
        private Button _tabMemoryBtn;
        private Button _tabRawBtn;
        private Button _tabConsoleBtn;
        private Label _toolbarStatusLabel;

        private XraiWorkflowGraphView _graphView;
        private XraiComponentInspectorView _inspectorView;

        [MenuItem("Tools/XR AI Toolkit/XR AI Studio", priority = 10)]
        public static XraiMainWorkspaceWindow ShowWindow()
        {
            XraiMainWorkspaceWindow win = GetWindow<XraiMainWorkspaceWindow>("XR AI Studio");
            win.minSize = new Vector2(960f, 560f);
            win.position = new Rect(100f, 60f, 1440f, 900f);
            return win;
        }

        private void OnEnable()
        {
            if (_graph == null)
            {
                string savedJson = EditorPrefs.GetString(PrefLastWorkflowJson, string.Empty);
                _currentFilePath = EditorPrefs.GetString(PrefLastWorkflowPath, string.Empty);
                _graph = WorkflowGraph.FromJson(savedJson) ?? new WorkflowGraph();
            }
            _lastSnapshot = _graph.ToJson();
        }

        private void OnDisable()
        {
            StopExecution();
            if (_graph != null)
            {
                EditorPrefs.SetString(PrefLastWorkflowJson, _graph.ToJson());
                EditorPrefs.SetString(PrefLastWorkflowPath, _currentFilePath ?? string.Empty);
            }
        }

        private void CreateGUI()
        {
            VisualElement root = rootVisualElement;
            root.Clear();
            root.AddToClassList("xrai-ws-root");

            StyleSheet uss = AssetDatabase.LoadAssetAtPath<StyleSheet>(
                "Packages/com.xrai.toolkit.core/Editor/Studio/XraiMainWorkspace.uss");
            if (uss != null) root.styleSheets.Add(uss);
            ApplyEditorThemeClass();

            BuildTopToolbar(root);

            // Middle 3-panel row
            var middleRow = new VisualElement();
            middleRow.AddToClassList("xrai-middle-row");
            root.Add(middleRow);

            BuildLeftLibrary(middleRow);
            AddVerticalSplitter(middleRow, _leftPanel, isLeft: true);
            BuildCenterCanvas(middleRow);
            AddVerticalSplitter(middleRow, _rightPanel, isLeft: false);
            BuildRightInspector(middleRow);

            AddHorizontalSplitter(root);
            BuildBottomPanel(root);

            RefreshAllFromGraph();
        }

        private void BuildTopToolbar(VisualElement root)
        {
            var toolbar = new VisualElement();
            toolbar.AddToClassList("xrai-toolbar");

            var left = new VisualElement();
            left.AddToClassList("xrai-toolbar-left");

            var badge = new Label("XR");
            badge.AddToClassList("xrai-brand-badge");
            left.Add(badge);

            var title = new Label("XR AI Studio");
            title.AddToClassList("xrai-brand-title");
            left.Add(title);

            _workflowNameField = new TextField { value = _graph.WorkflowName };
            _workflowNameField.AddToClassList("xrai-workflow-name");
            _workflowNameField.RegisterValueChangedCallback(e =>
            {
                _graph.WorkflowName = e.newValue;
                RecordUndoSnapshot();
            });
            left.Add(_workflowNameField);

            _toolbarStatusLabel = new Label();
            _toolbarStatusLabel.style.marginLeft = 10;
            _toolbarStatusLabel.style.fontSize = 11;
            _toolbarStatusLabel.style.color = new Color(0.58f, 0.64f, 0.72f);
            left.Add(_toolbarStatusLabel);

            toolbar.Add(left);

            var actions = new VisualElement();
            actions.AddToClassList("xrai-toolbar-actions");

            actions.Add(MakeToolbarButton("New", NewWorkflow, "xrai-tb-btn"));
            actions.Add(MakeToolbarButton("Open", OpenWorkflowDialog, "xrai-tb-btn"));
            actions.Add(MakeToolbarButton("Save", SaveWorkflowDialog, "xrai-tb-btn"));

            var sep1 = new VisualElement(); sep1.AddToClassList("xrai-toolbar-sep"); actions.Add(sep1);

            actions.Add(MakeToolbarButton("Undo", Undo, "xrai-tb-btn"));
            actions.Add(MakeToolbarButton("Redo", Redo, "xrai-tb-btn"));
            actions.Add(MakeToolbarButton("Arrange", AutoArrangeWorkflow, "xrai-tb-btn"));
            actions.Add(MakeToolbarButton("Doctor", ValidateWorkflowAction, "xrai-tb-btn"));
            actions.Add(MakeToolbarButton("Managers", XraiManagementHubWindow.ShowHub, "xrai-tb-btn"));

            var sep2 = new VisualElement(); sep2.AddToClassList("xrai-toolbar-sep"); actions.Add(sep2);

            _runBtn = MakeToolbarButton("Run", () => RunWorkflowAsync(null), "xrai-tb-btn-primary");
            actions.Add(_runBtn);

            _stopBtn = MakeToolbarButton("Stop", StopExecution, "xrai-tb-btn-stop");
            _stopBtn.style.display = DisplayStyle.None;
            actions.Add(_stopBtn);

            var sep3 = new VisualElement(); sep3.AddToClassList("xrai-toolbar-sep"); actions.Add(sep3);

            var themeModes = new List<EditorThemeMode>
            {
                EditorThemeMode.NeutralSlate,
                EditorThemeMode.GraphiteBlue,
                EditorThemeMode.UnityLight,
                EditorThemeMode.FollowUnityEditor
            };
            var themeDrop = new PopupField<EditorThemeMode>(themeModes, XraiEditorTheme.SelectedMode);
            themeDrop.tooltip = "Select XR AI Studio Editor Theme";
            themeDrop.style.width = 128;
            themeDrop.style.marginLeft = 4;
            themeDrop.formatSelectedValueCallback = m => m switch
            {
                EditorThemeMode.GraphiteBlue => "Graphite Blue",
                EditorThemeMode.UnityLight => "Unity Light",
                EditorThemeMode.FollowUnityEditor => "Follow Editor",
                _ => "Neutral Slate"
            };
            themeDrop.formatListItemCallback = themeDrop.formatSelectedValueCallback;
            themeDrop.RegisterValueChangedCallback(e =>
            {
                XraiEditorTheme.SelectedMode = e.newValue;
                ApplyEditorThemeClass();
                _graphView?.RefreshTheme();
                PopulateComponentLibrary();
                _inspectorView?.Render(_selectedNode);
                RefreshBottomPanel();
            });
            actions.Add(themeDrop);

            toolbar.Add(actions);
            root.Add(toolbar);
        }

        private void BuildLeftLibrary(VisualElement parent)
        {
            _leftPanel = new VisualElement();
            _leftPanel.AddToClassList("xrai-left-panel");

            var hdr = new Label("COMPONENT LIBRARY");
            hdr.AddToClassList("xrai-panel-header");
            _leftPanel.Add(hdr);

            var search = new TextField { value = _searchQuery };
            search.AddToClassList("xrai-search-box");
            search.textEdition.placeholder = "Search components...";
            search.tooltip = "Search components and UI prefabs";
            search.RegisterValueChangedCallback(e =>
            {
                _searchQuery = e.newValue ?? string.Empty;
                PopulateComponentLibrary();
            });
            _leftPanel.Add(search);

            _libraryScroll = new ScrollView();
            _libraryScroll.AddToClassList("xrai-lib-scroll");
            _leftPanel.Add(_libraryScroll);

            PopulateComponentLibrary();
            parent.Add(_leftPanel);
        }

        private void PopulateComponentLibrary()
        {
            _libraryScroll.Clear();
            string q = (_searchQuery ?? string.Empty).Trim().ToLowerInvariant();

            AddCategoryGroup("INPUT", ComponentCategory.Input, q);
            AddCategoryGroup("INTELLIGENCE", ComponentCategory.Intelligence, q);
            AddCategoryGroup("CONTROL FLOW", ComponentCategory.ControlFlow, q);
            AddCategoryGroup("OUTPUT", ComponentCategory.Output, q);
            AddCategoryGroup("UI PREFABS", ComponentCategory.UiPrefabs, q);
        }

        private void AddCategoryGroup(string title, ComponentCategory category, string query)
        {
            List<ComponentNodeDefinition> items = WorkflowComponentRegistry.All
                .Where(d => d.Category == category &&
                            (string.IsNullOrEmpty(query) ||
                             d.DisplayName.ToLowerInvariant().Contains(query) ||
                             d.Description.ToLowerInvariant().Contains(query)))
                .ToList();

            if (items.Count == 0) return;

            var catLbl = new Label(title);
            catLbl.AddToClassList("xrai-cat-header");
            _libraryScroll.Add(catLbl);

            foreach (ComponentNodeDefinition def in items)
            {
                var row = new VisualElement();
                row.AddToClassList("xrai-lib-item");
                if (!def.IsAvailable) row.AddToClassList("xrai-lib-item-unavailable");
                row.tooltip = def.IsAvailable ? def.Description : $"{def.Description}\nUnavailable: {def.UnavailableReason}";

                var left = new VisualElement();
                left.AddToClassList("xrai-lib-item-left");

                var iconWrap = new VisualElement();
                iconWrap.AddToClassList("xrai-lib-icon-wrap");
                iconWrap.Add(XraiVectorIcons.CreateComponentIcon(def.TypeId, XraiEditorTheme.GetCategoryAccent(def.TypeId, def.Category), 13f));
                left.Add(iconWrap);

                var name = new Label(def.DisplayName);
                name.AddToClassList("xrai-lib-name");
                left.Add(name);

                row.Add(left);

                if (!def.IsAvailable)
                {
                    var tag = new Label(def.IsUiPrefab ? "Stage 3" : "Unavailable");
                    tag.AddToClassList("xrai-lib-tag");
                    row.Add(tag);
                }
                else if (!def.IsUiPrefab)
                {
                    var grip = new Label("::");
                    grip.AddToClassList("xrai-drag-grip");
                    row.Add(grip);
                }

                if (def.IsUiPrefab)
                {
                    row.RegisterCallback<MouseDownEvent>(evt =>
                    {
                        if (evt.button == 0)
                        {
                            if (evt.clickCount >= 2)
                            {
                                XraiPrefabFactory.AddPrefabToActiveScene(def.TypeId);
                                SetToolbarStatus($"Added {def.DisplayName} to active scene.", isError: false);
                            }
                            else
                            {
                                XraiPrefabLibraryWindow.ShowWindow();
                            }
                        }
                    });
                }
                else
                {
                    row.RegisterCallback<PointerDownEvent>(evt =>
                    {
                        if (evt.button != 0) return;
                        DragAndDrop.PrepareStartDrag();
                        DragAndDrop.SetGenericData("XRAI_COMPONENT_TYPE", def.TypeId);
                        DragAndDrop.StartDrag(def.DisplayName);
                    });
                }

                _libraryScroll.Add(row);
            }
        }

        private void BuildCenterCanvas(VisualElement parent)
        {
            _canvasWrap = new VisualElement();
            _canvasWrap.AddToClassList("xrai-center-canvas-wrap");

            _graphView = new XraiWorkflowGraphView();
            _graphView.StretchToParentSize();
            _graphView.NodeSelected += node =>
            {
                _selectedNode = node;
                _inspectorView?.Render(_selectedNode);
            };
            _graphView.ConnectionRejected += reason =>
            {
                SetToolbarStatus(reason, isError: true);
                ToolkitDiagnosticRegistry.RecordEvent("Workspace", reason);
                RefreshBottomPanel();
            };
            _graphView.GraphMutated += () =>
            {
                RecordUndoSnapshot();
                UpdateEmptyAndRunState();
            };
            _canvasWrap.Add(_graphView);

            _emptyCanvasHint = new Label("Drag components from the left library onto this canvas to build an AI workflow.");
            _emptyCanvasHint.AddToClassList("xrai-canvas-empty-hint");
            _canvasWrap.Add(_emptyCanvasHint);

            var overlayTop = new VisualElement();
            overlayTop.AddToClassList("xrai-canvas-overlay-top");
            var fitBtn = MakeToolbarButton("Fit View", () => _graphView.FitToView(), "xrai-tb-btn");
            overlayTop.Add(fitBtn);
            _canvasWrap.Add(overlayTop);

            _canvasWrap.RegisterCallback<GeometryChangedEvent>(e =>
            {
                _graphView.LayoutMiniMap(e.newRect.width, e.newRect.height);
            });

            parent.Add(_canvasWrap);
        }

        private void BuildRightInspector(VisualElement parent)
        {
            _rightPanel = new VisualElement();
            _rightPanel.AddToClassList("xrai-right-panel");

            var hdr = new Label("COMPONENT INSPECTOR");
            hdr.AddToClassList("xrai-panel-header");
            _rightPanel.Add(hdr);

            var scroll = new ScrollView();
            scroll.AddToClassList("xrai-inspector-scroll");
            _rightPanel.Add(scroll);

            _inspectorView = new XraiComponentInspectorView(
                scroll,
                modifiedNode =>
                {
                    _graphView?.RefreshNode(modifiedNode.NodeId);
                    RecordUndoSnapshot();
                    UpdateEmptyAndRunState();
                },
                status =>
                {
                    SetToolbarStatus(status, isError: false);
                    RefreshBottomPanel();
                });

            parent.Add(_rightPanel);
        }

        private void BuildBottomPanel(VisualElement root)
        {
            _bottomPanel = new VisualElement();
            _bottomPanel.AddToClassList("xrai-bottom-panel");

            var header = new VisualElement();
            header.AddToClassList("xrai-bottom-header");

            var tabs = new VisualElement();
            tabs.AddToClassList("xrai-bottom-tabs");

            _tabPlaygroundBtn = MakeTabButton("Playground", BottomTab.Playground);
            _tabTraceBtn = MakeTabButton("Execution Trace", BottomTab.ExecutionTrace);
            _tabKnowledgeBtn = MakeTabButton("Knowledge", BottomTab.Knowledge);
            _tabContextBtn = MakeTabButton("Scene Context", BottomTab.SceneContext);
            _tabMemoryBtn = MakeTabButton("Memory", BottomTab.Memory);
            _tabRawBtn = MakeTabButton("Raw Response", BottomTab.RawResponse);
            _tabConsoleBtn = MakeTabButton("Console", BottomTab.Console);
            tabs.Add(_tabPlaygroundBtn);
            tabs.Add(_tabTraceBtn);
            tabs.Add(_tabKnowledgeBtn);
            tabs.Add(_tabContextBtn);
            tabs.Add(_tabMemoryBtn);
            tabs.Add(_tabRawBtn);
            tabs.Add(_tabConsoleBtn);
            header.Add(tabs);

            _collapseBtn = MakeToolbarButton("Collapse", ToggleBottomCollapse, "xrai-tb-btn");
            _collapseBtn.style.height = 22;
            header.Add(_collapseBtn);

            _bottomPanel.Add(header);

            _bottomBody = new VisualElement();
            _bottomBody.AddToClassList("xrai-bottom-body");
            _bottomPanel.Add(_bottomBody);

            root.Add(_bottomPanel);
            RefreshBottomPanel();
        }

        private Button MakeTabButton(string label, BottomTab tab)
        {
            var btn = new Button(() =>
            {
                _activeBottomTab = tab;
                if (_bottomCollapsed) ToggleBottomCollapse();
                RefreshBottomPanel();
            }) { text = label };
            btn.AddToClassList("xrai-tab-btn");
            return btn;
        }

        private void ToggleBottomCollapse()
        {
            _bottomCollapsed = !_bottomCollapsed;
            _bottomBody.style.display = _bottomCollapsed ? DisplayStyle.None : DisplayStyle.Flex;
            _bottomPanel.style.height = _bottomCollapsed ? 34f : 200f;
            _collapseBtn.text = _bottomCollapsed ? "Expand" : "Collapse";
        }

        private void RefreshBottomPanel()
        {
            if (_bottomBody == null) return;
            _tabPlaygroundBtn.EnableInClassList("xrai-tab-btn-active", _activeBottomTab == BottomTab.Playground);
            _tabTraceBtn.EnableInClassList("xrai-tab-btn-active", _activeBottomTab == BottomTab.ExecutionTrace);
            _tabKnowledgeBtn.EnableInClassList("xrai-tab-btn-active", _activeBottomTab == BottomTab.Knowledge);
            _tabContextBtn.EnableInClassList("xrai-tab-btn-active", _activeBottomTab == BottomTab.SceneContext);
            _tabMemoryBtn.EnableInClassList("xrai-tab-btn-active", _activeBottomTab == BottomTab.Memory);
            _tabRawBtn.EnableInClassList("xrai-tab-btn-active", _activeBottomTab == BottomTab.RawResponse);
            _tabConsoleBtn.EnableInClassList("xrai-tab-btn-active", _activeBottomTab == BottomTab.Console);

            _bottomBody.Clear();

            if (_activeBottomTab == BottomTab.Playground)
            {
                WorkflowNode activeLlm = _graph?.Nodes?.FirstOrDefault(n => n.NodeType == "llm");
                string providerSummary = activeLlm != null
                    ? $"{activeLlm.ProviderMode} • {activeLlm.Model}{(activeLlm.Streaming ? " (stream)" : "")}"
                    : "No LLM node in workflow";

                var headerBar = new VisualElement();
                headerBar.AddToClassList("xrai-chat-header");

                var leftMeta = new Label($"Provider: {providerSummary}  |  Status: {_executionStatusText}");
                leftMeta.style.fontSize = 11;
                leftMeta.style.color = new Color(0.58f, 0.64f, 0.72f);
                headerBar.Add(leftMeta);

                var rightMeta = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center } };
                if (_lastExecutionResult?.SynthesizedAudioWav != null && _lastExecutionResult.SynthesizedAudioWav.Length > 44)
                {
                    var playAudioBtn = MakeToolbarButton("Play Audio", () =>
                    {
                        if (XRAI.Toolkit.Runtime.Voice.WavUtility.TryCreateAudioClip(_lastExecutionResult.SynthesizedAudioWav, "PlaygroundPreview", out AudioClip clip, out string err))
                        {
                            AudioSource src = UnityEngine.Object.FindFirstObjectByType<AudioSource>();
                            if (src == null)
                            {
                                var go = new GameObject("XRAI_AudioOutput");
                                src = go.AddComponent<AudioSource>();
                            }
                            src.clip = clip;
                            src.Play();
                            SetToolbarStatus($"Playing audio preview ({clip.length:F1}s) on '{src.gameObject.name}'.", isError: false);
                        }
                        else
                        {
                            SetToolbarStatus($"Audio preview error: {err}", isError: true);
                        }
                    }, "xrai-tb-btn");
                    playAudioBtn.style.height = 22;
                    rightMeta.Add(playAudioBtn);
                }

                var clearBtn = MakeToolbarButton("Clear", () =>
                {
                    _messages.Clear();
                    _executionStatusText = "Ready";
                    RefreshBottomPanel();
                }, "xrai-tb-btn");
                clearBtn.style.height = 22;
                rightMeta.Add(clearBtn);
                headerBar.Add(rightMeta);
                _bottomBody.Add(headerBar);

                var scroll = new ScrollView();
                scroll.style.flexGrow = 1;
                scroll.style.marginBottom = 6;

                if (_messages.Count == 0)
                {
                    var empty = new Label("Submit a question below (Send) or run the workflow's Text Input node (Run).");
                    empty.style.color = new Color(0.58f, 0.64f, 0.72f);
                    empty.style.fontSize = 12;
                    scroll.Add(empty);
                }
                else
                {
                    foreach (PlaygroundMessage msg in _messages)
                    {
                        var card = new VisualElement();
                        card.AddToClassList("xrai-chat-msg");
                        card.AddToClassList(msg.IsUser ? "xrai-chat-user" : (msg.IsError ? "xrai-chat-error" : "xrai-chat-assistant"));

                        var metaRow = new VisualElement();
                        metaRow.AddToClassList("xrai-chat-meta");

                        string metaText = msg.IsUser
                            ? msg.AuthorLabel
                            : $"{msg.ProviderModelLabel}{(msg.LatencyMs > 0 ? $" • {msg.LatencyMs:F0} ms" : "")}";
                        var metaLbl = new Label(metaText);
                        metaLbl.style.fontSize = 10;
                        metaLbl.style.unityFontStyleAndWeight = FontStyle.Bold;
                        metaLbl.style.color = msg.IsError
                            ? new Color(0.937f, 0.267f, 0.267f)
                            : new Color(0.58f, 0.64f, 0.72f);
                        metaRow.Add(metaLbl);

                        if (!msg.IsUser && !msg.IsError && !string.IsNullOrEmpty(msg.Text))
                        {
                            string copyText = msg.Text;
                            var copyBtn = MakeToolbarButton("Copy", () =>
                            {
                                EditorGUIUtility.systemCopyBuffer = copyText;
                                SetToolbarStatus("Copied response to clipboard.", isError: false);
                            }, "xrai-tb-btn");
                            copyBtn.style.height = 18;
                            copyBtn.style.fontSize = 10;
                            metaRow.Add(copyBtn);
                        }
                        card.Add(metaRow);

                        var bodyLbl = new Label(string.IsNullOrEmpty(msg.Text) ? "..." : msg.Text);
                        bodyLbl.style.whiteSpace = WhiteSpace.Normal;
                        bodyLbl.style.fontSize = 12;
                        bodyLbl.style.color = msg.IsError
                            ? new Color(0.937f, 0.267f, 0.267f)
                            : new Color(0.886f, 0.910f, 0.941f);
                        card.Add(bodyLbl);

                        scroll.Add(card);
                    }
                }
                _bottomBody.Add(scroll);

                var inputRow = new VisualElement();
                inputRow.style.flexDirection = FlexDirection.Row;
                inputRow.style.alignItems = Align.Center;

                var promptField = new TextField { value = _playgroundPrompt };
                promptField.AddToClassList("xrai-input");
                promptField.textEdition.placeholder = "Ask the AI workflow...";
                promptField.style.flexGrow = 1;
                promptField.RegisterValueChangedCallback(e => _playgroundPrompt = e.newValue ?? string.Empty);
                inputRow.Add(promptField);

                var sendBtn = MakeToolbarButton("Send", () => RunWorkflowAsync(_playgroundPrompt), "xrai-tb-btn-primary");
                sendBtn.SetEnabled(!_isExecuting && !string.IsNullOrWhiteSpace(_playgroundPrompt) && WorkflowValidator.Validate(_graph).IsValid);
                inputRow.Add(sendBtn);

                if (_isExecuting)
                {
                    var stopBtn = MakeToolbarButton("Stop", StopExecution, "xrai-tb-btn-stop");
                    inputRow.Add(stopBtn);
                }

                promptField.RegisterValueChangedCallback(e =>
                {
                    sendBtn.SetEnabled(!_isExecuting && !string.IsNullOrWhiteSpace(e.newValue) && WorkflowValidator.Validate(_graph).IsValid);
                });

                _bottomBody.Add(inputRow);
            }
            else if (_activeBottomTab == BottomTab.ExecutionTrace)
            {
                var scroll = new ScrollView();
                scroll.style.flexGrow = 1;
                if (_traces.Count == 0)
                {
                    var empty = new Label("No execution trace yet. Run a valid workflow to inspect node timings and outputs.");
                    empty.style.color = new Color(0.58f, 0.64f, 0.72f);
                    scroll.Add(empty);
                }
                else
                {
                    foreach (WorkflowTraceEntry t in _traces)
                    {
                        var row = new Label($"[{t.Status}] {t.NodeTitle} ({t.DurationMs:F0} ms) — {t.Details}");
                        row.style.fontSize = 11;
                        row.style.marginBottom = 3;
                        row.style.whiteSpace = WhiteSpace.Normal;
                        row.AddToClassList(t.Status == "Succeeded" ? "xrai-status-ok" : (t.Status == "Failed" ? "xrai-status-err" : "xrai-status-warn"));
                        scroll.Add(row);
                    }
                }
                _bottomBody.Add(scroll);
            }
            else if (_activeBottomTab == BottomTab.Knowledge)
            {
                var scroll = new ScrollView { style = { flexGrow = 1 } };
                if (_lastExecutionResult == null || _lastExecutionResult.Citations.Count == 0)
                {
                    var empty = new Label("No retrieved passages yet. Connect a RAG node and run the workflow.");
                    empty.style.color = new Color(0.58f, 0.64f, 0.72f);
                    scroll.Add(empty);
                }
                else
                {
                    foreach (var c in _lastExecutionResult.Citations)
                    {
                        var lbl = new Label($"[{c.SourceTitle} #{c.ChunkId} | score={c.RelevanceScore:F2}] {c.Content}");
                        lbl.style.fontSize = 11;
                        lbl.style.whiteSpace = WhiteSpace.Normal;
                        lbl.style.marginBottom = 4;
                        scroll.Add(lbl);
                    }
                }
                _bottomBody.Add(scroll);
            }
            else if (_activeBottomTab == BottomTab.SceneContext)
            {
                var scroll = new ScrollView { style = { flexGrow = 1 } };
                string text = _lastExecutionResult != null && !string.IsNullOrWhiteSpace(_lastExecutionResult.CapturedContextSummary)
                    ? _lastExecutionResult.CapturedContextSummary
                    : "No scene context captured yet. Connect a Scene Context node and run the workflow.";
                var lbl = new Label(text) { style = { fontSize = 11, whiteSpace = WhiteSpace.Normal, color = new Color(0.886f, 0.910f, 0.941f) } };
                scroll.Add(lbl);
                _bottomBody.Add(scroll);
            }
            else if (_activeBottomTab == BottomTab.Memory)
            {
                var scroll = new ScrollView { style = { flexGrow = 1 } };
                string text = _lastExecutionResult != null && !string.IsNullOrWhiteSpace(_lastExecutionResult.MemorySummary)
                    ? _lastExecutionResult.MemorySummary
                    : "No memory state recorded yet. Connect a Memory node and run the workflow.";
                var lbl = new Label(text) { style = { fontSize = 11, whiteSpace = WhiteSpace.Normal, color = new Color(0.886f, 0.910f, 0.941f) } };
                scroll.Add(lbl);
                _bottomBody.Add(scroll);
            }
            else if (_activeBottomTab == BottomTab.RawResponse)
            {
                var scroll = new ScrollView { style = { flexGrow = 1 } };
                string text = _lastExecutionResult != null && !string.IsNullOrWhiteSpace(_lastExecutionResult.RawResponseJson)
                    ? $"Tokens: prompt={_lastExecutionResult.PromptTokens}, completion={_lastExecutionResult.CompletionTokens}\n\n{_lastExecutionResult.RawResponseJson}"
                    : "No raw provider response yet.";
                var lbl = new Label(text) { style = { fontSize = 11, whiteSpace = WhiteSpace.Normal, color = new Color(0.886f, 0.910f, 0.941f) } };
                scroll.Add(lbl);
                _bottomBody.Add(scroll);
            }
            else // Console
            {
                var topRow = new VisualElement();
                topRow.style.flexDirection = FlexDirection.Row;
                topRow.style.justifyContent = Justify.FlexEnd;
                var clearBtn = MakeToolbarButton("Clear Logs", () =>
                {
                    ToolkitDiagnosticRegistry.Reset();
                    RefreshBottomPanel();
                }, "xrai-tb-btn");
                clearBtn.style.height = 20;
                topRow.Add(clearBtn);
                _bottomBody.Add(topRow);

                var scroll = new ScrollView();
                scroll.style.flexGrow = 1;
                IReadOnlyList<DiagnosticEvent> events = ToolkitDiagnosticRegistry.GetEventsSnapshot();
                if (events.Count == 0)
                {
                    var empty = new Label("No diagnostic events recorded.");
                    empty.style.color = new Color(0.58f, 0.64f, 0.72f);
                    scroll.Add(empty);
                }
                else
                {
                    for (int i = events.Count - 1; i >= Math.Max(0, events.Count - 40); i--)
                    {
                        DiagnosticEvent ev = events[i];
                        var line = new Label($"[{ev.TimestampUtc:HH:mm:ss}] [{ev.Source}] {ev.Message}");
                        line.style.fontSize = 11;
                        line.style.color = new Color(0.886f, 0.910f, 0.941f);
                        line.style.whiteSpace = WhiteSpace.Normal;
                        scroll.Add(line);
                    }
                }
                _bottomBody.Add(scroll);
            }
        }

        // Public & Toolbar Operations
        public WorkflowGraph GetCurrentGraph() => _graph;

        public XraiNodeView AddComponentNode(string nodeType, Vector2 position)
        {
            XraiNodeView view = _graphView?.AddNodeAt(nodeType, position);
            UpdateEmptyAndRunState();
            return view;
        }

        public void NewWorkflow()
        {
            _graph = new WorkflowGraph();
            _selectedNode = null;
            _currentFilePath = string.Empty;
            _traces.Clear();
            _messages.Clear();
            _playgroundPrompt = string.Empty;
            _executionStatusText = "Ready";
            _activeRunToken = string.Empty;
            _undoStack.Clear();
            _redoStack.Clear();
            _lastSnapshot = _graph.ToJson();
            RefreshAllFromGraph();
        }

        public void SaveWorkflowToPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            _currentFilePath = path;
            File.WriteAllText(path, _graph.ToJson());
            EditorPrefs.SetString(PrefLastWorkflowPath, _currentFilePath);
            EditorPrefs.SetString(PrefLastWorkflowJson, _graph.ToJson());
            SetToolbarStatus($"Saved: {Path.GetFileName(path)}", isError: false);
        }

        public bool LoadWorkflowFromPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return false;
            WorkflowGraph loaded = WorkflowGraph.FromJson(File.ReadAllText(path));
            if (loaded == null) return false;
            _graph = loaded;
            _currentFilePath = path;
            _selectedNode = null;
            _undoStack.Clear();
            _redoStack.Clear();
            _lastSnapshot = _graph.ToJson();
            RefreshAllFromGraph();
            SetToolbarStatus($"Loaded: {Path.GetFileName(path)}", isError: false);
            return true;
        }

        private void SaveWorkflowDialog()
        {
            string path = EditorUtility.SaveFilePanel("Save XR AI Workflow", Application.dataPath, _graph.WorkflowName, "json");
            if (!string.IsNullOrEmpty(path)) SaveWorkflowToPath(path);
        }

        private void OpenWorkflowDialog()
        {
            string path = EditorUtility.OpenFilePanel("Open XR AI Workflow", Application.dataPath, "json");
            if (!string.IsNullOrEmpty(path)) LoadWorkflowFromPath(path);
        }

        public void Undo()
        {
            if (_undoStack.Count == 0) return;
            _redoStack.Push(_graph.ToJson());
            _graph = WorkflowGraph.FromJson(_undoStack.Pop()) ?? new WorkflowGraph();
            _lastSnapshot = _graph.ToJson();
            _selectedNode = null;
            RefreshAllFromGraph();
        }

        public void Redo()
        {
            if (_redoStack.Count == 0) return;
            _undoStack.Push(_graph.ToJson());
            _graph = WorkflowGraph.FromJson(_redoStack.Pop()) ?? new WorkflowGraph();
            _lastSnapshot = _graph.ToJson();
            _selectedNode = null;
            RefreshAllFromGraph();
        }

        public void AutoArrangeWorkflow()
        {
            if (_graph == null || _graph.Nodes.Count == 0) return;
            int col0 = 0, col1 = 0, col2 = 0;
            foreach (WorkflowNode n in _graph.Nodes)
            {
                ComponentNodeDefinition def = WorkflowComponentRegistry.Find(n.NodeType);
                ComponentCategory cat = def?.Category ?? ComponentCategory.Intelligence;
                if (cat == ComponentCategory.Input)
                {
                    n.PositionX = 60f;
                    n.PositionY = 80f + col0++ * 160f;
                }
                else if (cat == ComponentCategory.Output)
                {
                    n.PositionX = 680f;
                    n.PositionY = 80f + col2++ * 160f;
                }
                else
                {
                    n.PositionX = 360f;
                    n.PositionY = 80f + col1++ * 180f;
                }
            }
            RecordUndoSnapshot();
            RefreshAllFromGraph();
            _graphView?.FitToView();
        }

        private void ValidateWorkflowAction()
        {
            WorkflowDoctorReport report = WorkflowDoctorService.Diagnose(_graph);
            _traces.Clear();
            foreach (XRAI.Toolkit.Runtime.Workflow.DoctorCheckItem item in report.Items)
            {
                _traces.Add(new WorkflowTraceEntry
                {
                    NodeId = item.AffectedNodeId,
                    NodeTitle = item.Title,
                    Status = item.Severity == DoctorItemSeverity.Passed ? "Succeeded" : (item.Severity == DoctorItemSeverity.Warning ? "Skipped" : "Failed"),
                    Details = $"{item.Explanation} {(string.IsNullOrEmpty(item.QuickFixId) ? "" : $"[QuickFix: {item.QuickFixId}]")}".Trim()
                });
                ToolkitDiagnosticRegistry.RecordEvent("WorkflowDoctor", $"[{item.Severity}] {item.Explanation}");
            }

            if (report.CanRun)
            {
                SetToolbarStatus($"Doctor: {report.PassedCount} passed, {report.WarningCount} warning(s).", isError: false);
            }
            else
            {
                string firstErr = report.Items.FirstOrDefault(i => i.Severity == DoctorItemSeverity.BlockingError)?.Explanation ?? "Validation failed.";
                SetToolbarStatus(firstErr, isError: true);
                _activeBottomTab = BottomTab.ExecutionTrace;
            }
            RefreshBottomPanel();
        }

        private async void RunWorkflowAsync(string promptOverride)
        {
            if (_isExecuting) return;
            StopExecution();

            string runToken = Guid.NewGuid().ToString("N");
            _activeRunToken = runToken;
            _isExecuting = true;
            _runCts = new CancellationTokenSource();
            _traces.Clear();

            WorkflowNode activeLlm = _graph?.Nodes?.FirstOrDefault(n => n.NodeType == "llm");
            string providerTag = activeLlm != null ? $"{activeLlm.ProviderMode} • {activeLlm.Model}" : "LLM";

            // Determine authoritative question preview for user bubble
            string resolvedQuestion = !string.IsNullOrWhiteSpace(promptOverride) ? promptOverride.Trim() : null;
            string questionSource = "Playground Input";
            if (resolvedQuestion == null && activeLlm != null)
            {
                WorkflowEdge qEdge = _graph.Edges.FirstOrDefault(e => e.ToNodeId == activeLlm.NodeId && e.ToPortId == "query_in");
                WorkflowNode txtNode = qEdge != null ? _graph.Nodes.FirstOrDefault(n => n.NodeId == qEdge.FromNodeId && n.NodeType == "text_input") : null;
                resolvedQuestion = txtNode?.SampleInputText?.Trim();
                questionSource = "Text Input Node";
            }

            if (!string.IsNullOrWhiteSpace(resolvedQuestion))
            {
                _messages.Add(new PlaygroundMessage
                {
                    RunToken = runToken,
                    IsUser = true,
                    AuthorLabel = $"You ({questionSource})",
                    Text = resolvedQuestion
                });
            }

            var assistantMsg = new PlaygroundMessage
            {
                RunToken = runToken,
                IsUser = false,
                ProviderModelLabel = providerTag,
                Text = string.Empty
            };
            _messages.Add(assistantMsg);
            _executionStatusText = activeLlm != null && activeLlm.Streaming ? "Streaming..." : "Running...";
            if (!string.IsNullOrWhiteSpace(promptOverride)) _playgroundPrompt = string.Empty;

            UpdateRunControls();
            RefreshBottomPanel();

            bool uiUpdatePending = false;
            WorkflowExecutionResult res = await WorkflowRunner.ExecuteAsync(
                _graph,
                promptOverride,
                delta =>
                {
                    if (_activeRunToken != runToken || string.IsNullOrEmpty(delta)) return;
                    assistantMsg.Text += delta;
                    if (!uiUpdatePending)
                    {
                        uiUpdatePending = true;
                        EditorApplication.delayCall += () =>
                        {
                            uiUpdatePending = false;
                            if (_activeRunToken == runToken) RefreshBottomPanel();
                        };
                    }
                },
                trace => { if (_activeRunToken == runToken) _traces.Add(trace); },
                _runCts.Token);

            if (_activeRunToken != runToken) return;

            _isExecuting = false;
            _lastExecutionResult = res;
            assistantMsg.LatencyMs = res.TotalDurationMs;
            if (res.Succeeded)
            {
                assistantMsg.Text = res.Answer;
                assistantMsg.IsError = false;
                _executionStatusText = $"Succeeded ({res.TotalDurationMs:F0} ms)";
                SetToolbarStatus($"Completed in {res.TotalDurationMs:F0} ms", isError: false);
            }
            else
            {
                assistantMsg.Text = res.ErrorMessage;
                assistantMsg.IsError = true;
                _executionStatusText = "Failed";
                SetToolbarStatus($"Execution failed: {res.ErrorMessage}", isError: true);
            }

            UpdateRunControls();
            RefreshBottomPanel();
        }

        private void StopExecution()
        {
            _activeRunToken = string.Empty;
            if (_runCts != null && !_runCts.IsCancellationRequested) _runCts.Cancel();
            _runCts?.Dispose();
            _runCts = null;
            if (_isExecuting) _executionStatusText = "Stopped";
            _isExecuting = false;
            UpdateRunControls();
            RefreshBottomPanel();
        }

        private void RefreshAllFromGraph()
        {
            if (_workflowNameField != null) _workflowNameField.SetValueWithoutNotify(_graph.WorkflowName);
            _graphView?.LoadGraph(_graph);
            _inspectorView?.Render(_selectedNode);
            UpdateEmptyAndRunState();
            RefreshBottomPanel();
        }

        private void UpdateEmptyAndRunState()
        {
            if (_emptyCanvasHint != null)
            {
                _emptyCanvasHint.style.display = _graph.Nodes.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            }
            UpdateRunControls();
        }

        private void UpdateRunControls()
        {
            if (_runBtn == null || _stopBtn == null) return;
            WorkflowValidationReport val = WorkflowValidator.Validate(_graph);
            _runBtn.SetEnabled(!_isExecuting && val.IsValid);
            _runBtn.tooltip = val.IsValid ? "Execute current workflow" : string.Join("\n", val.Errors);
            _stopBtn.style.display = _isExecuting ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void RecordUndoSnapshot()
        {
            string current = _graph.ToJson();
            if (current == _lastSnapshot) return;
            _undoStack.Push(_lastSnapshot);
            _redoStack.Clear();
            _lastSnapshot = current;
            EditorPrefs.SetString(PrefLastWorkflowJson, current);
        }

        public void ApplyEditorThemeClass()
        {
            EditorThemeMode resolved = XraiEditorTheme.ResolvedMode;
            rootVisualElement.EnableInClassList("xrai-theme-graphite-blue", resolved == EditorThemeMode.GraphiteBlue);
            rootVisualElement.EnableInClassList("xrai-theme-unity-light", resolved == EditorThemeMode.UnityLight);
        }

        private void SetToolbarStatus(string msg, bool isError)
        {
            if (_toolbarStatusLabel == null) return;
            _toolbarStatusLabel.text = msg;
            _toolbarStatusLabel.style.color = isError
                ? XraiEditorTheme.Current.Error
                : XraiEditorTheme.Current.Success;
        }

        private static Button MakeToolbarButton(string text, Action onClick, string ussClass)
        {
            var btn = new Button(onClick) { text = text };
            btn.AddToClassList(ussClass);
            return btn;
        }

        private void AddVerticalSplitter(VisualElement parent, VisualElement targetPanel, bool isLeft)
        {
            var splitter = new VisualElement();
            splitter.AddToClassList("xrai-v-splitter");
            bool dragging = false;
            float startX = 0f;
            float startW = 0f;

            splitter.RegisterCallback<PointerDownEvent>(e =>
            {
                dragging = true;
                startX = e.position.x;
                startW = targetPanel.resolvedStyle.width;
                splitter.CapturePointer(e.pointerId);
            });
            splitter.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (!dragging) return;
                float delta = e.position.x - startX;
                float newW = isLeft ? startW + delta : startW - delta;
                targetPanel.style.width = Mathf.Clamp(newW, 180f, 520f);
            });
            splitter.RegisterCallback<PointerUpEvent>(e =>
            {
                dragging = false;
                if (splitter.HasPointerCapture(e.pointerId)) splitter.ReleasePointer(e.pointerId);
            });
            parent.Add(splitter);
        }

        private void AddHorizontalSplitter(VisualElement root)
        {
            var splitter = new VisualElement();
            splitter.AddToClassList("xrai-h-splitter");
            bool dragging = false;
            float startY = 0f;
            float startH = 0f;

            splitter.RegisterCallback<PointerDownEvent>(e =>
            {
                dragging = true;
                startY = e.position.y;
                startH = _bottomPanel.resolvedStyle.height;
                splitter.CapturePointer(e.pointerId);
            });
            splitter.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (!dragging || _bottomCollapsed) return;
                float delta = startY - e.position.y;
                _bottomPanel.style.height = Mathf.Clamp(startH + delta, 100f, 450f);
            });
            splitter.RegisterCallback<PointerUpEvent>(e =>
            {
                dragging = false;
                if (splitter.HasPointerCapture(e.pointerId)) splitter.ReleasePointer(e.pointerId);
            });
            root.Add(splitter);
        }
    }
}
