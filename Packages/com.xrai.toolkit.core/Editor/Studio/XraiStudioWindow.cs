using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using XRAI.Toolkit.Runtime;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Memory;
using XRAI.Toolkit.Runtime.Providers;

namespace XRAI.Toolkit.Studio.Editor
{
    public enum StudioSection
    {
        Overview,
        Applications,
        Templates,
        AiResources,
        Workflows,
        Playground,
        Monitoring,
        Settings
    }

    public sealed class PlaygroundTurnEntry
    {
        public string Role;
        public string Text;
        public bool IsError;
        public string TraceSummary;
    }

    /// <summary>
    /// Phase 15 Professional XR AI Studio — Application-First No-Code Workspace.
    /// Vertical slice: Overview -> Create AI Chatbot -> Discover Model -> Generate Application -> Live Playground.
    /// </summary>
    public class XraiStudioWindow : EditorWindow
    {
        private static readonly (StudioSection Section, string Label)[] NavItems =
        {
            (StudioSection.Overview, "Overview"),
            (StudioSection.Applications, "Applications"),
            (StudioSection.Templates, "Templates & Builder"),
            (StudioSection.AiResources, "AI Resources"),
            (StudioSection.Workflows, "Workflows"),
            (StudioSection.Playground, "Playground"),
            (StudioSection.Monitoring, "Monitoring"),
            (StudioSection.Settings, "Settings")
        };

        private StudioSection _activeSection = StudioSection.Overview;
        private readonly Dictionary<StudioSection, Button> _navButtons = new Dictionary<StudioSection, Button>();

        private AiApplicationBundle _appBundle;
        private AiApplicationDefinition _selectedApp;

        // 3-Step Builder state
        private int _builderStep = 1;
        private AiApplicationDefinition _draftApp;
        private List<string> _discoveredModels = new List<string> { "qwen3:4b" };
        private string _builderConnectionStatus = "Not tested yet.";

        // Playground & Studio state
        private readonly List<PlaygroundTurnEntry> _chatHistory = new List<PlaygroundTurnEntry>();
        private readonly List<KnowledgeEvidence> _studioKnowledgeChunks = new List<KnowledgeEvidence>();
        private readonly List<StudioExecutionRecord> _executionHistory = new List<StudioExecutionRecord>();
        private int _resourceSubTab = 0; // 0=Models, 1=Knowledge, 2=Scene, 3=Memory&Voice, 4=Evaluation
        private ProjectDoctorReport _doctorReport;
        private bool _showFirstTimeWizard;
        private int _firstTimeStep = 1;
        private CancellationTokenSource _playgroundCts;
        private bool _isStreaming;
        private string _lastTraceJson = "Run a prompt in Playground to inspect context, evidence, tool calls, and latency.";

        // Layout containers
        private VisualElement _contentHost;
        private Label _statusLabel;
        private Label _activeAppBadge;

        // Legacy application-first studio window retained as internal class only; Stage 1 Main Workspace owns the menu item.
        public static void ShowStudio()
        {
            XraiStudioWindow win = GetWindow<XraiStudioWindow>("XR AI Studio");
            win.minSize = new Vector2(960f, 620f);
        }

        private void OnEnable()
        {
            _appBundle = AiApplicationStore.Load();
            _showFirstTimeWizard = !_appBundle.FirstTimeSetupCompleted;
            if (_selectedApp == null && _appBundle.Applications.Count > 0)
            {
                _selectedApp = _appBundle.Applications[0];
            }
            if (_draftApp == null)
            {
                _draftApp = AiApplicationStore.CreateFromTemplate(ApplicationTemplateKind.AiChatbot);
            }
        }

        private void OnDisable()
        {
            CancelActiveInference();
        }

        private void CreateGUI()
        {
            if (_appBundle == null) _appBundle = AiApplicationStore.Load();
            if (_draftApp == null) _draftApp = AiApplicationStore.CreateFromTemplate(ApplicationTemplateKind.AiChatbot);

            VisualElement root = rootVisualElement;
            root.Clear();
            _navButtons.Clear();

            StyleSheet theme = XraiUiComponents.LoadTheme();
            if (theme != null) root.styleSheets.Add(theme);
            root.AddToClassList("xrai-root");

            // Left Navigation Sidebar
            var sidebar = new VisualElement();
            sidebar.AddToClassList("xrai-sidebar");

            var navTop = new VisualElement();
            var brand = new VisualElement();
            brand.AddToClassList("xrai-brand");
            var bt = new Label("XR AI Studio");
            bt.AddToClassList("xrai-brand-title");
            var bs = new Label("v0.1.0 • No-Code AI Platform");
            bs.AddToClassList("xrai-brand-sub");
            brand.Add(bt);
            brand.Add(bs);
            navTop.Add(brand);

            foreach (var item in NavItems)
            {
                StudioSection sec = item.Section;
                var btn = new Button(() => NavigateTo(sec)) { text = item.Label };
                btn.AddToClassList("xrai-nav-btn");
                _navButtons[sec] = btn;
                navTop.Add(btn);
            }
            sidebar.Add(navTop);

            var navFooter = new VisualElement { style = { paddingTop = 8, borderTopWidth = 1, borderTopColor = new Color(0.16f, 0.19f, 0.24f) } };
#if VR_BUILDER_PRESENT
            navFooter.Add(XraiUiComponents.CreateBadge("VR Builder 5.9.0", BadgeTone.Success));
#else
            navFooter.Add(XraiUiComponents.CreateBadge("Standalone Unity", BadgeTone.Accent));
#endif
            sidebar.Add(navFooter);
            root.Add(sidebar);

            // Right Main Shell
            var main = new VisualElement();
            main.AddToClassList("xrai-main");

            // Top Bar
            var topbar = new VisualElement();
            topbar.AddToClassList("xrai-topbar");
            var topLeft = new VisualElement();
            topLeft.AddToClassList("xrai-row");
            _activeAppBadge = XraiUiComponents.CreateBadge(
                _selectedApp != null ? $"Active App: {_selectedApp.Name}" : "No Active App",
                _selectedApp != null ? BadgeTone.Accent : BadgeTone.Neutral);
            topLeft.Add(_activeAppBadge);
            topbar.Add(topLeft);

            var topActions = new VisualElement();
            topActions.AddToClassList("xrai-row");
            topActions.Add(XraiUiComponents.CreatePrimaryButton("+ Create AI App", () => StartBuilderFor(ApplicationTemplateKind.AiChatbot)));
            topbar.Add(topActions);
            main.Add(topbar);

            _contentHost = new VisualElement { style = { flexGrow = 1 } };
            main.Add(_contentHost);

            // Status Bar
            var statusbar = new VisualElement();
            statusbar.AddToClassList("xrai-statusbar");
            _statusLabel = new Label("Ready.") { style = { fontSize = 11, color = new Color(0.58f, 0.64f, 0.72f) } };
            statusbar.Add(_statusLabel);
            statusbar.Add(new Label("No silent mock fallback • Credentials via env vars") { style = { fontSize = 10, color = new Color(0.45f, 0.50f, 0.58f) } });
            main.Add(statusbar);

            root.Add(main);
            NavigateTo(_activeSection);
        }

        public void NavigateTo(StudioSection section)
        {
            _activeSection = section;
            // Issue 6 fix: always update active sidebar highlight on navigation
            foreach (var kvp in _navButtons)
            {
                if (kvp.Key == section) kvp.Value.AddToClassList("xrai-nav-btn--active");
                else kvp.Value.RemoveFromClassList("xrai-nav-btn--active");
            }

            if (_activeAppBadge != null)
            {
                _activeAppBadge.text = _selectedApp != null ? $"Active App: {_selectedApp.Name}" : "No Active App";
            }

            if (_contentHost == null) return;
            _contentHost.Clear();

            VisualElement view = section switch
            {
                StudioSection.Overview => BuildOverviewView(),
                StudioSection.Applications => BuildApplicationsView(),
                StudioSection.Templates => BuildTemplatesAndBuilderView(),
                StudioSection.AiResources => BuildAiResourcesHubView(),
                StudioSection.Workflows => XraiStudioMonitoringAndAppsViews.BuildWorkflowsBridgeView(),
                StudioSection.Playground => BuildPlaygroundView(),
                StudioSection.Monitoring => XraiStudioMonitoringAndAppsViews.BuildMonitoringView(_executionHistory, s => _statusLabel.text = s, () => NavigateTo(StudioSection.Monitoring)),
                StudioSection.Settings => XraiStudioMonitoringAndAppsViews.BuildSettingsView(s => _statusLabel.text = s, () => NavigateTo(StudioSection.Settings)),
                _ => BuildOverviewView()
            };
            _contentHost.Add(view);
        }

        private void StartBuilderFor(ApplicationTemplateKind kind)
        {
            _draftApp = AiApplicationStore.CreateFromTemplate(kind, existingBundle: _appBundle);
            _builderStep = 2; // Jump straight to Step 2 when a specific card is clicked, or user can go back to Step 1
            _builderConnectionStatus = "Not tested yet.";
            NavigateTo(StudioSection.Templates);
        }

        private VisualElement BuildOverviewView()
        {
            if (_showFirstTimeWizard)
            {
                return XraiFirstTimeSetupView.BuildWizard(
                    _firstTimeStep,
                    s => _firstTimeStep = s,
                    _doctorReport,
                    r => _doctorReport = r,
                    _appBundle,
                    () => { _showFirstTimeWizard = false; NavigateTo(StudioSection.Overview); },
                    s => _statusLabel.text = s,
                    () => NavigateTo(StudioSection.Overview));
            }

            var scroll = new ScrollView();
            scroll.AddToClassList("xrai-scroll");

            var hdrActions = new VisualElement();
            hdrActions.AddToClassList("xrai-row");
            var wizBtn = XraiUiComponents.CreateSecondaryButton("First-Time Setup", () => { _firstTimeStep = 1; _showFirstTimeWizard = true; NavigateTo(StudioSection.Overview); });
            wizBtn.style.marginRight = 8;
            hdrActions.Add(wizBtn);
            hdrActions.Add(XraiUiComponents.CreatePrimaryButton("Create AI Chatbot", () => StartBuilderFor(ApplicationTemplateKind.AiChatbot)));

            scroll.Add(XraiUiComponents.CreatePageHeader(
                "Build AI Applications for Unity & XR",
                "Create a working AI assistant in 3 guided steps without writing integration code.",
                hdrActions));

            scroll.Add(XraiSpecializedTemplateViews.BuildProjectDoctorCard(
                _doctorReport,
                r => _doctorReport = r,
                s => _statusLabel.text = s,
                () => NavigateTo(StudioSection.Overview)));

            var cardsGrid = new VisualElement();
            cardsGrid.AddToClassList("xrai-card-grid");

            AddTemplateQuickCard(cardsGrid, "AI Chatbot", "Multi-turn conversational assistant with streaming and memory.", ApplicationTemplateKind.AiChatbot, "Fastest Start");
            AddTemplateQuickCard(cardsGrid, "Document Assistant", "Grounded Q&A over TXT, MD, CSV, and uncompressed PDF docs.", ApplicationTemplateKind.DocumentAssistant, "RAG");
            AddTemplateQuickCard(cardsGrid, "Context-Aware Assistant", "Reads explicitly approved Unity scene objects & states.", ApplicationTemplateKind.ContextAwareAssistant, "Scene AI");
            AddTemplateQuickCard(cardsGrid, "Intelligent NPC", "Character personality, memory, approved actions & Animator trigger.", ApplicationTemplateKind.IntelligentNpc, "NPC");
            AddTemplateQuickCard(cardsGrid, "Voice Assistant", "TTS audio output + REST STT push-to-talk contract.", ApplicationTemplateKind.VoiceAssistant, "Audio");
            AddTemplateQuickCard(cardsGrid, "VR Training Assistant", "Guided procedure with SOP checks & observed-state verification.", ApplicationTemplateKind.VrTrainingAssistant, "Training");

            scroll.Add(cardsGrid);

            var recentCard = XraiUiComponents.CreateCard("Your AI Applications", "Select an application to configure or test in Playground.");
            if (_appBundle.Applications.Count == 0)
            {
                recentCard.Add(XraiUiComponents.CreateEmptyState(
                    "No AI applications yet",
                    "Click 'Create AI Chatbot' above to build and test your first AI application in under 2 minutes.",
                    "Create AI Chatbot",
                    () => StartBuilderFor(ApplicationTemplateKind.AiChatbot)));
            }
            else
            {
                foreach (AiApplicationDefinition app in _appBundle.Applications)
                {
                    var row = new VisualElement { style = { flexDirection = FlexDirection.Row, justifyContent = Justify.SpaceBetween, alignItems = Align.Center, paddingTop = 6, paddingBottom = 6, borderBottomWidth = 1, borderBottomColor = new Color(0.18f, 0.21f, 0.27f) } };
                    var info = new VisualElement();
                    info.Add(new Label(app.Name) { style = { unityFontStyleAndWeight = FontStyle.Bold } });
                    info.Add(new Label($"{app.Readiness} • {app.Template} • {app.ProviderKind} ({(app.ProviderKind == LlmProviderKind.Mock ? "mock" : app.Model)})") { style = { fontSize = 11, color = new Color(0.58f, 0.64f, 0.72f) } });
                    row.Add(info);

                    var btns = new VisualElement();
                    btns.AddToClassList("xrai-row");
                    var openPg = XraiUiComponents.CreatePrimaryButton("Open Playground", () =>
                    {
                        _selectedApp = app;
                        NavigateTo(StudioSection.Playground);
                    });
                    openPg.style.marginRight = 6;
                    btns.Add(openPg);
                    btns.Add(XraiUiComponents.CreateSecondaryButton("Configure", () =>
                    {
                        _selectedApp = app;
                        NavigateTo(StudioSection.Applications);
                    }));
                    row.Add(btns);
                    recentCard.Add(row);
                }
            }
            scroll.Add(recentCard);
            return scroll;
        }

        private void AddTemplateQuickCard(VisualElement grid, string title, string desc, ApplicationTemplateKind kind, string badge)
        {
            VisualElement card = XraiUiComponents.CreateCard(title, desc, isTile: true);
            card.Insert(0, XraiUiComponents.CreateBadge(badge, BadgeTone.Accent));
            card.Add(XraiUiComponents.CreatePrimaryButton("Create", () => StartBuilderFor(kind)));
            grid.Add(card);
        }

        private VisualElement BuildApplicationsView()
        {
            var scroll = new ScrollView();
            scroll.AddToClassList("xrai-scroll");
            scroll.Add(XraiUiComponents.CreatePageHeader(
                "Applications",
                "Manage independent AI applications in this project. Each application owns its own configuration and session.",
                XraiUiComponents.CreatePrimaryButton("+ New Application", () => { _builderStep = 1; NavigateTo(StudioSection.Templates); })));

            if (_appBundle.Applications.Count == 0)
            {
                scroll.Add(XraiUiComponents.CreateEmptyState("No applications created yet", "Use the 3-step Application Builder to create your first application.", "Open Builder", () => { _builderStep = 1; NavigateTo(StudioSection.Templates); }));
                return scroll;
            }

            foreach (AiApplicationDefinition app in _appBundle.Applications.ToList())
            {
                string sceneName = string.IsNullOrEmpty(app.AssociatedScenePath) ? "Active Scene" : System.IO.Path.GetFileNameWithoutExtension(app.AssociatedScenePath);
                VisualElement card = XraiUiComponents.CreateCard(app.Name, $"{app.Template} • Status: {app.Readiness} • Scene: {sceneName} • Model: {(app.ProviderKind == LlmProviderKind.Mock ? "mock" : app.Model)}");
                var row = new VisualElement();
                row.AddToClassList("xrai-row");
                BadgeTone stTone = app.Readiness >= ApplicationReadinessStatus.Generated ? BadgeTone.Success : app.Readiness == ApplicationReadinessStatus.Failed ? BadgeTone.Error : BadgeTone.Warning;
                row.Add(XraiUiComponents.CreateBadge(app.Readiness.ToString(), stTone));
                row.Add(XraiUiComponents.CreateBadge(app.DenyUnregisteredActions ? "Actions: Deny Unregistered" : "Custom Actions", BadgeTone.Success));
                if (app.EnableKnowledge) row.Add(XraiUiComponents.CreateBadge("Knowledge", BadgeTone.Accent));
                if (app.EnableSceneAwareness) row.Add(XraiUiComponents.CreateBadge("Scene Context", BadgeTone.Accent));
                if (app.EnableVoiceOutput) row.Add(XraiUiComponents.CreateBadge("Voice", BadgeTone.Accent));
                card.Add(row);

                var actions = new VisualElement { style = { marginTop = 8 } };
                actions.AddToClassList("xrai-row");
                var pgBtn = XraiUiComponents.CreatePrimaryButton("Open Playground", () => { _selectedApp = app; NavigateTo(StudioSection.Playground); });
                pgBtn.style.marginRight = 6;
                actions.Add(pgBtn);

                var genPlayBtn = XraiUiComponents.CreateSecondaryButton("Generate & Play", () =>
                {
                    AiApplicationGenerator.GenerateIntoActiveScene(app, _appBundle);
                    EditorApplication.isPlaying = true;
                });
                genPlayBtn.style.marginRight = 6;
                actions.Add(genPlayBtn);

                var cfgBtn = XraiUiComponents.CreateSecondaryButton(_selectedApp == app ? "Configuring Below" : "Configure", () => { _selectedApp = app; NavigateTo(StudioSection.Applications); });
                cfgBtn.style.marginRight = 6;
                actions.Add(cfgBtn);

                var dupBtn = XraiUiComponents.CreateSecondaryButton("Duplicate", () =>
                {
                    AiApplicationStore.Duplicate(_appBundle, app);
                    AiApplicationStore.Save(_appBundle);
                    NavigateTo(StudioSection.Applications);
                });
                dupBtn.style.marginRight = 6;
                actions.Add(dupBtn);

                actions.Add(XraiUiComponents.CreateDangerButton("Delete", () =>
                {
                    if (!EditorUtility.DisplayDialog("Delete Application", $"Delete '{app.Name}'? (Scene GameObjects are preserved.)", "Delete", "Cancel"))
                        return;
                    _appBundle.Applications.Remove(app);
                    if (_selectedApp == app) _selectedApp = _appBundle.Applications.FirstOrDefault();
                    AiApplicationStore.Save(_appBundle);
                    NavigateTo(StudioSection.Applications);
                }));
                card.Add(actions);
                scroll.Add(card);
            }

            if (_selectedApp != null)
            {
                scroll.Add(XraiStudioMonitoringAndAppsViews.BuildUnifiedAppConfigurator(
                    _selectedApp,
                    _appBundle,
                    NavigateTo,
                    s => _statusLabel.text = s,
                    () => NavigateTo(StudioSection.Applications)));
            }
            return scroll;
        }

        private VisualElement BuildTemplatesAndBuilderView()
        {
            var scroll = new ScrollView();
            scroll.AddToClassList("xrai-scroll");

            scroll.Add(XraiUiComponents.CreatePageHeader(
                "3-Step AI Application Builder",
                $"Step {_builderStep} of 3 — {( _builderStep == 1 ? "Choose Application Type" : _builderStep == 2 ? "Configure AI Model & Instructions" : "Preview, Generate & Test" )}"));

            // Step indicator pills
            var stepsRow = new VisualElement { style = { marginBottom = 12 } };
            stepsRow.AddToClassList("xrai-row");
            stepsRow.Add(XraiUiComponents.CreateBadge("1. Choose Type", _builderStep == 1 ? BadgeTone.Accent : BadgeTone.Neutral));
            stepsRow.Add(XraiUiComponents.CreateBadge("2. Model & Capabilities", _builderStep == 2 ? BadgeTone.Accent : BadgeTone.Neutral));
            stepsRow.Add(XraiUiComponents.CreateBadge("3. Preview & Generate", _builderStep == 3 ? BadgeTone.Accent : BadgeTone.Neutral));
            scroll.Add(stepsRow);

            if (_builderStep == 1)
            {
                var card = XraiUiComponents.CreateCard("Step 1: Choose Application Type", "Select a verified template for your Unity/XR use case.");
                var grid = new VisualElement();
                grid.AddToClassList("xrai-card-grid");
                foreach (ApplicationTemplateKind kind in Enum.GetValues(typeof(ApplicationTemplateKind)))
                {
                    VisualElement tile = XraiUiComponents.CreateCard(AiApplicationStore.GetDefaultName(kind), $"Template: {kind}", isTile: true);
                    tile.Add(XraiUiComponents.CreatePrimaryButton("Select", () =>
                    {
                        _draftApp = AiApplicationStore.CreateFromTemplate(kind);
                        _builderStep = 2;
                        NavigateTo(StudioSection.Templates);
                    }));
                    grid.Add(tile);
                }
                card.Add(grid);
                scroll.Add(card);
            }
            else if (_builderStep == 2)
            {
                scroll.Add(XraiSpecializedTemplateViews.BuildSpecializedStep2(
                    _draftApp,
                    _studioKnowledgeChunks,
                    ref _builderConnectionStatus,
                    s => _builderConnectionStatus = s,
                    s => _statusLabel.text = s,
                    () => NavigateTo(StudioSection.Templates)));

                bool ready = AiApplicationStore.ValidateTemplateReadiness(_draftApp, out _);
                var nav = new VisualElement { style = { marginTop = 10, justifyContent = Justify.SpaceBetween } };
                nav.AddToClassList("xrai-row");
                nav.Add(XraiUiComponents.CreateSecondaryButton("← Back", () => { _builderStep = 1; NavigateTo(StudioSection.Templates); }));
                Button nextBtn = XraiUiComponents.CreatePrimaryButton("Next: Preview & Generate →", () => { _builderStep = 3; NavigateTo(StudioSection.Templates); });
                nextBtn.SetEnabled(ready);
                nav.Add(nextBtn);
                scroll.Add(nav);
            }
            else
            {
                GenerationPreviewReport preview = AiApplicationGenerator.PreviewGeneration(_draftApp);
                var card = XraiUiComponents.CreateCard("Step 3: Preview, Generate & Test", "Review exact scene changes before generating.");
                card.Add(new Label($"Application: {_draftApp.Name}") { style = { unityFontStyleAndWeight = FontStyle.Bold, marginBottom = 4 } });
                card.Add(new Label($"Scene GameObject: {preview.GameObjectName} ({preview.ExistingObjectAction})"));
                card.Add(new Label($"Provider & Model: {preview.ProviderSummary}"));
                card.Add(new Label($"Components: {string.Join(", ", preview.ComponentsToAttach)}"));
                if (preview.CreatedUiOrAssets.Count > 0)
                    card.Add(new Label($"UI / Scene Assets: {string.Join(", ", preview.CreatedUiOrAssets)}"));
                if (preview.WiredBindings.Count > 0)
                    card.Add(new Label($"Auto-Wired Bindings: {string.Join(", ", preview.WiredBindings)}"));
                card.Add(new Label($"Session Isolation ID: {preview.SessionId}"));
                card.Add(new Label($"Action Guardrail: {( _draftApp.DenyUnregisteredActions ? "Deny unregistered actions (Safe Default)" : "Custom" )}"));

                if (preview.HasConflict)
                {
                    card.Add(XraiUiComponents.CreateStatusBanner(preview.ConflictMessage, HelpBoxMessageType.Warning));
                }

                var nav = new VisualElement { style = { marginTop = 12, justifyContent = Justify.SpaceBetween } };
                nav.AddToClassList("xrai-row");
                nav.Add(XraiUiComponents.CreateSecondaryButton("← Back", () => { _builderStep = 2; NavigateTo(StudioSection.Templates); }));

                var genGroup = new VisualElement();
                genGroup.AddToClassList("xrai-row");
                var genOnlyBtn = XraiUiComponents.CreateSecondaryButton("Generate Only", () =>
                {
                    GameObject go = AiApplicationGenerator.GenerateIntoActiveScene(_draftApp, _appBundle);
                    _draftApp.Verification.Level4UnityWiring = VerificationLevelStatus.Passed;
                    _selectedApp = _draftApp;
                    _draftApp = AiApplicationStore.CreateFromTemplate(ApplicationTemplateKind.AiChatbot, existingBundle: _appBundle);
                    _builderStep = 1;
                    _statusLabel.text = $"Generated '{_selectedApp.Name}' on GameObject '{go.name}'.";
                    NavigateTo(StudioSection.Playground);
                });
                genOnlyBtn.style.marginRight = 6;
                genGroup.Add(genOnlyBtn);

                genGroup.Add(XraiUiComponents.CreatePrimaryButton("Generate & Play", () =>
                {
                    GameObject go = AiApplicationGenerator.GenerateIntoActiveScene(_draftApp, _appBundle);
                    _draftApp.Verification.Level4UnityWiring = VerificationLevelStatus.Passed;
                    _selectedApp = _draftApp;
                    _draftApp = AiApplicationStore.CreateFromTemplate(ApplicationTemplateKind.AiChatbot, existingBundle: _appBundle);
                    _builderStep = 1;
                    _statusLabel.text = $"Generated '{_selectedApp.Name}' on '{go.name}' — entering Play Mode.";
                    EditorApplication.isPlaying = true;
                }));
                nav.Add(genGroup);
                card.Add(nav);
                scroll.Add(card);
            }
            return scroll;
        }

        private VisualElement BuildPlaygroundView()
        {
            var root = new VisualElement { style = { flexGrow = 1, paddingLeft = 18, paddingRight = 18, paddingTop = 14, paddingBottom = 14 } };

            var headerActions = new VisualElement();
            headerActions.AddToClassList("xrai-row");
            if (_appBundle.Applications.Count > 0)
            {
                List<string> names = _appBundle.Applications.Select(a => a.Name).ToList();
                int idx = Math.Max(0, _appBundle.Applications.IndexOf(_selectedApp));
                var appPicker = new PopupField<string>("Application", names, names[idx]);
                appPicker.RegisterValueChangedCallback(e =>
                {
                    int newIdx = names.IndexOf(e.newValue);
                    if (newIdx >= 0) _selectedApp = _appBundle.Applications[newIdx];
                    NavigateTo(StudioSection.Playground);
                });
                appPicker.style.minWidth = 240;
                headerActions.Add(appPicker);
            }
            root.Add(XraiUiComponents.CreatePageHeader("Interactive Playground", "Multi-turn conversation with live streaming and execution trace.", headerActions));

            if (_selectedApp == null)
            {
                root.Add(XraiUiComponents.CreateEmptyState("No Application Selected", "Create an AI application first to test live responses in the Playground.", "Create AI Chatbot", () => StartBuilderFor(ApplicationTemplateKind.AiChatbot)));
                return root;
            }

            var split = new VisualElement();
            split.AddToClassList("xrai-split");

            // Left: Conversation
            var leftCard = XraiUiComponents.CreateCard($"Chat — {_selectedApp.Name}", $"{_selectedApp.ProviderKind} • {(_selectedApp.ProviderKind == LlmProviderKind.Mock ? "mock" : _selectedApp.Model)}");
            leftCard.AddToClassList("xrai-split-left");
            leftCard.style.flexDirection = FlexDirection.Column;

            var chatScroll = new ScrollView { style = { flexGrow = 1, minHeight = 240, maxHeight = 380, marginBottom = 8 } };
            if (_chatHistory.Count == 0)
            {
                chatScroll.Add(new Label("Send a message below to test a live response from this application.") { style = { color = new Color(0.58f, 0.64f, 0.72f) } });
            }
            else
            {
                foreach (PlaygroundTurnEntry turn in _chatHistory)
                {
                    var bubble = new VisualElement();
                    bubble.AddToClassList(turn.IsError ? "xrai-chat-bubble-err" : turn.Role == "User" ? "xrai-chat-bubble-user" : "xrai-chat-bubble-ai");
                    bubble.Add(new Label($"{turn.Role}  {turn.TraceSummary}") { style = { fontSize = 10, color = new Color(0.58f, 0.64f, 0.72f), marginBottom = 2 } });
                    bubble.Add(new Label(turn.Text) { style = { whiteSpace = WhiteSpace.Normal } });
                    chatScroll.Add(bubble);
                }
            }
            leftCard.Add(chatScroll);

            var inputField = new TextField { value = "Hello! Confirm you are ready and summarize your instructions.", multiline = true };
            inputField.style.minHeight = 48;
            inputField.style.marginBottom = 8;
            leftCard.Add(inputField);

            var btnRow = new VisualElement();
            btnRow.AddToClassList("xrai-row");
            var sendBtn = XraiUiComponents.CreatePrimaryButton(_isStreaming ? "Streaming..." : "Send", () => _ = SendPlaygroundPromptAsync(inputField.value));
            sendBtn.SetEnabled(!_isStreaming);
            sendBtn.style.marginRight = 6;
            btnRow.Add(sendBtn);

            var stopBtn = XraiUiComponents.CreateDangerButton("Stop", () => CancelActiveInference());
            stopBtn.SetEnabled(_isStreaming);
            stopBtn.style.marginRight = 6;
            btnRow.Add(stopBtn);

            btnRow.Add(XraiUiComponents.CreateSecondaryButton("Clear Chat", () =>
            {
                _chatHistory.Clear();
                SessionMemoryStore.ClearSession(_selectedApp.SessionId);
                NavigateTo(StudioSection.Playground);
            }));
            leftCard.Add(btnRow);
            split.Add(leftCard);

            // Right: Synchronized Execution Trace
            var rightCard = XraiUiComponents.CreateCard("Execution Trace", "Live provider, latency, memory, context & validation details.");
            rightCard.AddToClassList("xrai-split-right");
            var traceOut = new TextField { value = _lastTraceJson, multiline = true, isReadOnly = true };
            traceOut.style.flexGrow = 1;
            traceOut.style.minHeight = 300;
            traceOut.style.whiteSpace = WhiteSpace.Normal;
            rightCard.Add(traceOut);
            split.Add(rightCard);

            root.Add(split);
            return root;
        }

        private async Task SendPlaygroundPromptAsync(string prompt)
        {
            if (string.IsNullOrWhiteSpace(prompt) || _selectedApp == null) return;
            CancelActiveInference();
            _playgroundCts = new CancellationTokenSource();
            _isStreaming = true;

            _chatHistory.Add(new PlaygroundTurnEntry { Role = "User", Text = prompt });
            var aiTurn = new PlaygroundTurnEntry { Role = "Assistant", Text = "...", TraceSummary = "(streaming)" };
            _chatHistory.Add(aiTurn);
            NavigateTo(StudioSection.Playground);

            var sw = Stopwatch.StartNew();
            try
            {
                if (_selectedApp.MemoryMode != MemoryModeKind.None)
                {
                    SessionMemoryStore.AppendTurn(_selectedApp.SessionId, "user", prompt, _selectedApp.MaxMemoryTurns);
                }

                IAiAssistantProvider provider = AiApplicationStore.CreateProviderForApp(_selectedApp);
                var req = new AiQueryRequest
                {
                    RequestId = Guid.NewGuid().ToString("N"),
                    SessionId = _selectedApp.SessionId,
                    Question = prompt,
                    Context = new XrContextSnapshot
                    {
                        SessionId = _selectedApp.SessionId,
                        KnowledgeBaseId = _selectedApp.KnowledgeBaseId
                    }
                };

                AiQueryResponse resp;
                if (provider is IStreamingAiProvider streaming)
                {
                    aiTurn.Text = string.Empty;
                    resp = await streaming.QueryStreamingAsync(req, tok =>
                    {
                        aiTurn.Text += tok;
                    }, _playgroundCts.Token);
                }
                else
                {
                    resp = await provider.QueryAsync(req, _playgroundCts.Token);
                }

                sw.Stop();
                if (resp != null && resp.Status == AiRequestStatus.Succeeded)
                {
                    aiTurn.Text = string.IsNullOrWhiteSpace(resp.Answer) ? aiTurn.Text : resp.Answer;
                    aiTurn.TraceSummary = $"{_selectedApp.ProviderKind} • {sw.ElapsedMilliseconds}ms";
                    if (_selectedApp.MemoryMode != MemoryModeKind.None)
                    {
                        SessionMemoryStore.AppendTurn(_selectedApp.SessionId, "assistant", aiTurn.Text, _selectedApp.MaxMemoryTurns);
                    }
                }
                else
                {
                    aiTurn.IsError = true;
                    aiTurn.Text = $"[{resp?.Status}] {resp?.Error?.Message}";
                    aiTurn.TraceSummary = $"{_selectedApp.ProviderKind} • {sw.ElapsedMilliseconds}ms • ERROR";
                }

                _lastTraceJson = Newtonsoft.Json.JsonConvert.SerializeObject(new
                {
                    application = _selectedApp.Name,
                    sessionId = _selectedApp.SessionId,
                    provider = _selectedApp.ProviderKind.ToString(),
                    model = _selectedApp.ProviderKind == LlmProviderKind.Mock ? "mock" : _selectedApp.Model,
                    status = resp?.Status.ToString() ?? "Unknown",
                    latencyMs = sw.Elapsed.TotalMilliseconds,
                    citations = resp?.Citations?.Count ?? 0,
                    memoryTurns = SessionMemoryStore.GetTurns(_selectedApp.SessionId).Count,
                    error = resp?.Error?.Message
                }, Newtonsoft.Json.Formatting.Indented);
                _executionHistory.Add(new StudioExecutionRecord
                {
                    TimestampUtc = DateTime.UtcNow.ToString("HH:mm:ss"),
                    ApplicationName = _selectedApp.Name,
                    Provider = _selectedApp.ProviderKind.ToString(),
                    Model = _selectedApp.ProviderKind == LlmProviderKind.Mock ? "mock" : _selectedApp.Model,
                    Status = resp?.Status.ToString() ?? "Unknown",
                    LatencyMs = sw.Elapsed.TotalMilliseconds,
                    Error = resp?.Error?.Message ?? string.Empty
                });
                _statusLabel.text = $"Playground response: {aiTurn.TraceSummary}";
            }
            catch (OperationCanceledException)
            {
                aiTurn.IsError = true;
                aiTurn.Text = "Request cancelled by user.";
            }
            catch (Exception ex)
            {
                aiTurn.IsError = true;
                aiTurn.Text = $"Provider error: {ex.Message}";
            }
            finally
            {
                _isStreaming = false;
                NavigateTo(StudioSection.Playground);
            }
        }

        private void CancelActiveInference()
        {
            if (_playgroundCts != null && !_playgroundCts.IsCancellationRequested)
            {
                _playgroundCts.Cancel();
            }
            _playgroundCts?.Dispose();
            _playgroundCts = null;
        }

        private VisualElement BuildAiResourcesHubView()
        {
            var container = new VisualElement { style = { flexGrow = 1 } };
            var subBar = new VisualElement { style = { flexDirection = FlexDirection.Row, paddingLeft = 18, paddingTop = 10, paddingBottom = 6, backgroundColor = new Color(0.09f, 0.11f, 0.15f), borderBottomWidth = 1, borderBottomColor = new Color(0.16f, 0.19f, 0.24f) } };
            string[] labels = { "Model Hub", "Knowledge Studio", "Scene Intelligence", "Memory & Voice", "Evaluation Lab" };
            for (int i = 0; i < labels.Length; i++)
            {
                int idx = i;
                Button b = idx == _resourceSubTab
                    ? XraiUiComponents.CreatePrimaryButton(labels[i], () => { _resourceSubTab = idx; NavigateTo(StudioSection.AiResources); })
                    : XraiUiComponents.CreateSecondaryButton(labels[i], () => { _resourceSubTab = idx; NavigateTo(StudioSection.AiResources); });
                b.style.marginRight = 6;
                subBar.Add(b);
            }
            container.Add(subBar);

            VisualElement subView = _resourceSubTab switch
            {
                0 => XraiStudioResourcesViews.BuildModelHubView(_selectedApp, _discoveredModels, s => _statusLabel.text = s, () => NavigateTo(StudioSection.AiResources)),
                1 => XraiStudioResourcesViews.BuildKnowledgeStudioView(_selectedApp, _studioKnowledgeChunks, s => _statusLabel.text = s, () => NavigateTo(StudioSection.AiResources)),
                2 => XraiStudioResourcesViews.BuildSceneIntelligenceView(_selectedApp, s => _statusLabel.text = s, () => NavigateTo(StudioSection.AiResources)),
                3 => XraiStudioResourcesViews.BuildMemoryAndVoiceView(_selectedApp, s => _statusLabel.text = s, () => NavigateTo(StudioSection.AiResources)),
                _ => XraiStudioResourcesViews.BuildEvaluationLabView(_selectedApp, s => _statusLabel.text = s, () => NavigateTo(StudioSection.AiResources))
            };
            container.Add(subView);
            return container;
        }
    }
}
