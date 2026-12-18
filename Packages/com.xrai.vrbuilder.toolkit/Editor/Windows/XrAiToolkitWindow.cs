using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using UnityEditor;
using UnityEngine;
using VRBuilder.Core;
using VRBuilder.Core.Configuration;
using VRBuilder.Core.Editor;
using VRBuilder.Core.Editor.Configuration;
using VRBuilder.Core.Editor.ProcessAssets;
using XRAI.Toolkit.Runtime;
using XRAI.Toolkit.Runtime.Context;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Evaluation;
using XRAI.Toolkit.Runtime.Session;
using XRAI.Toolkit.VRBuilder.Editor.Services;
using XRAI.Toolkit.VRBuilder.Editor.Workflows;

namespace XRAI.Toolkit.VRBuilder.Editor.Windows
{
    /// <summary>
    /// Unified Developer Workspace for XR AI Toolkit: Overview, Guided Setup Wizard,
    /// AI Providers & Connection Tester, Knowledge Base, XR Context, Workflow Templates,
    /// Evaluation Dashboard, Runtime Request/Response Inspector, Samples, and Documentation.
    /// </summary>
    public class XrAiToolkitWindow : EditorWindow
    {
        private enum WorkspaceSection
        {
            Overview,
            QuickStart,
            AiProviders,
            KnowledgeBase,
            XrContext,
            WorkflowTemplates,
            AiEvaluation,
            RuntimeDiagnostics,
            Samples,
            Documentation
        }

        private static readonly string[] SectionLabels =
        {
            "1. Overview",
            "2. Quick Start",
            "3. AI Providers",
            "4. Knowledge Base",
            "5. XR Context",
            "6. Workflow Templates",
            "7. AI Evaluation",
            "8. Runtime Diagnostics",
            "9. Samples",
            "10. Documentation"
        };

        private WorkspaceSection _activeSection = WorkspaceSection.Overview;
        private SetupWizardState _wizardState;
        private WorkflowTemplateConfig _templateConfig;
        private WorkflowTemplateKind _templateKind = WorkflowTemplateKind.AiGuidedProcedure;
        private int _wizardStep = 1;
        private Vector2 _mainScroll;
        private Vector2 _diagScroll;
        private string _statusMessage = "Ready.";
        private MessageType _statusType = MessageType.Info;
        private ConnectionTestReport _lastConnReport;
        private bool _isTestingConnection;
        private string _inspectSessionId = "sess-equip-sample";
        private readonly List<EvaluationResult> _recordedEvaluations = new List<EvaluationResult>();
        private EvaluationReport _lastEvalReport;

        [MenuItem("Tools/XR AI Toolkit/Configuration & Diagnostics")]
        public static void ShowWindow()
        {
            XrAiToolkitWindow win = GetWindow<XrAiToolkitWindow>("XR AI Toolkit");
            win.minSize = new Vector2(820f, 520f);
        }

        [MenuItem("Tools/XR AI Toolkit/Setup Wizard")]
        public static void ShowSetupWizard()
        {
            XrAiToolkitWindow win = GetWindow<XrAiToolkitWindow>("XR AI Toolkit");
            win.minSize = new Vector2(820f, 520f);
            win._activeSection = WorkspaceSection.QuickStart;
            win._wizardStep = 1;
        }

        private void OnEnable()
        {
            _wizardState = SetupWizardService.LoadNonSensitivePreferences();
            _templateConfig = SetupWizardService.ToTemplateConfig(_wizardState);
        }

        private void OnGUI()
        {
            if (_wizardState == null) _wizardState = SetupWizardService.LoadNonSensitivePreferences();
            if (_templateConfig == null) _templateConfig = SetupWizardService.ToTemplateConfig(_wizardState);

            EditorGUILayout.BeginHorizontal();
            DrawNavigationRail();
            DrawMainContent();
            EditorGUILayout.EndHorizontal();
        }

        private void DrawNavigationRail()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox, GUILayout.Width(190f), GUILayout.ExpandHeight(true));
            EditorGUILayout.LabelField("XR AI Toolkit v0.1.0", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("VR Builder 5.9.0", EditorStyles.miniLabel);
            EditorGUILayout.Space(6);

            for (int i = 0; i < SectionLabels.Length; i++)
            {
                bool selected = (int)_activeSection == i;
                GUIStyle style = selected ? EditorStyles.toolbarButton : EditorStyles.miniButton;
                if (GUILayout.Button(SectionLabels[i], style, GUILayout.Height(26f)))
                {
                    _activeSection = (WorkspaceSection)i;
                }
            }

            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Open Process Editor", GUILayout.Height(26f)))
            {
                TryOpenProcessEditor();
            }
            EditorGUILayout.EndVertical();
        }

        private void DrawMainContent()
        {
            EditorGUILayout.BeginVertical(GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            _mainScroll = EditorGUILayout.BeginScrollView(_mainScroll);

            switch (_activeSection)
            {
                case WorkspaceSection.Overview: DrawOverview(); break;
                case WorkspaceSection.QuickStart: DrawQuickStartWizard(); break;
                case WorkspaceSection.AiProviders: DrawAiProviders(); break;
                case WorkspaceSection.KnowledgeBase: DrawKnowledgeBase(); break;
                case WorkspaceSection.XrContext: DrawXrContext(); break;
                case WorkspaceSection.WorkflowTemplates: DrawWorkflowTemplates(); break;
                case WorkspaceSection.AiEvaluation: DrawEvaluationDashboard(); break;
                case WorkspaceSection.RuntimeDiagnostics: DrawRuntimeInspector(); break;
                case WorkspaceSection.Samples: DrawSamples(); break;
                case WorkspaceSection.Documentation: DrawDocumentation(); break;
            }

            EditorGUILayout.EndScrollView();
            EditorGUILayout.HelpBox(_statusMessage, _statusType);
            EditorGUILayout.EndVertical();
        }

        private void DrawOverview()
        {
            EditorGUILayout.LabelField("Overview", EditorStyles.boldLabel);
            DependencyCheckResult deps = SetupWizardService.CheckDependencies();
            EditorGUILayout.HelpBox(deps.Summary, deps.UnityCompatible && deps.VrBuilderCorePresent ? MessageType.Info : MessageType.Warning);

            EditorGUILayout.LabelField("Active Provider", AiToolkitRuntimeRegistry.Provider?.ProviderName ?? "None (Defaulting to unconfigured)");
            EditorGUILayout.LabelField("Active Evaluation Profile", AiToolkitRuntimeRegistry.ActiveEvaluationProfile?.ProfileId ?? "None");
            EditorGUILayout.LabelField("RuntimeConfigurator in Scene", RuntimeConfigurator.Exists ? "Yes" : "No (Required for Process Editor)");
            EditorGUILayout.LabelField("Saved VR Builder Processes", RuntimeConfiguratorEditor.IsProcessListEmpty() ? "0 (Generate via Quick Start or Templates)" : "Available");

            EditorGUILayout.Space(8);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Launch 9-Step Setup Wizard", GUILayout.Height(30f)))
            {
                _activeSection = WorkspaceSection.QuickStart;
                _wizardStep = 1;
            }
            if (GUILayout.Button("Test AI Connection", GUILayout.Height(30f)))
            {
                _activeSection = WorkspaceSection.AiProviders;
            }
            if (GUILayout.Button("Generate Workflow Template", GUILayout.Height(30f)))
            {
                _activeSection = WorkspaceSection.WorkflowTemplates;
            }
            EditorGUILayout.EndHorizontal();
        }

        private void DrawQuickStartWizard()
        {
            EditorGUILayout.LabelField($"Guided Setup Wizard — Step {_wizardStep} of 9", EditorStyles.boldLabel);
            EditorGUILayout.Space(4);

            switch (_wizardStep)
            {
                case 1:
                    EditorGUILayout.LabelField("Step 1: Check Unity & VR Builder Dependencies", EditorStyles.boldLabel);
                    DependencyCheckResult deps = SetupWizardService.CheckDependencies();
                    EditorGUILayout.HelpBox(deps.Summary, deps.VrBuilderCorePresent && deps.ProcessEnginePresent ? MessageType.Info : MessageType.Error);
                    break;
                case 2:
                    EditorGUILayout.LabelField("Step 2: Select AI Provider", EditorStyles.boldLabel);
                    _wizardState.ProviderChoice = (WizardProviderChoice)EditorGUILayout.EnumPopup(new GUIContent("Provider", "Choose Mock for offline testing or REST for an external backend."), _wizardState.ProviderChoice);
                    break;
                case 3:
                    EditorGUILayout.LabelField("Step 3: Configure Endpoint, Timeout & Environment Auth", EditorStyles.boldLabel);
                    using (new EditorGUI.DisabledScope(_wizardState.ProviderChoice == WizardProviderChoice.Mock))
                    {
                        _wizardState.EndpointUrl = EditorGUILayout.TextField("Endpoint URL", _wizardState.EndpointUrl);
                        _wizardState.BearerEnvVarName = EditorGUILayout.TextField(new GUIContent("Bearer Env Var Name", "Environment variable name holding bearer token. Plaintext tokens are never saved in assets."), _wizardState.BearerEnvVarName);
                    }
                    _wizardState.TimeoutSeconds = EditorGUILayout.FloatField("Timeout (s)", _wizardState.TimeoutSeconds);
                    break;
                case 4:
                    EditorGUILayout.LabelField("Step 4: Configure Knowledge Source / KB Identifier", EditorStyles.boldLabel);
                    _wizardState.KnowledgeBaseId = EditorGUILayout.TextField("Knowledge Base ID", _wizardState.KnowledgeBaseId);
                    break;
                case 5:
                    EditorGUILayout.LabelField("Step 5: Select Required AI Capabilities", EditorStyles.boldLabel);
                    _wizardState.EnableContextCapture = EditorGUILayout.Toggle("XR Context Capture", _wizardState.EnableContextCapture);
                    _wizardState.EnableKnowledgeGrounding = EditorGUILayout.Toggle("Knowledge Grounding & Citations", _wizardState.EnableKnowledgeGrounding);
                    _wizardState.EnableActionGuardrails = EditorGUILayout.Toggle("Approved-Action Guardrails", _wizardState.EnableActionGuardrails);
                    _wizardState.EnableObservedStateValidation = EditorGUILayout.Toggle("Observed-State Validation", _wizardState.EnableObservedStateValidation);
                    _wizardState.EnableClarification = EditorGUILayout.Toggle("Clarification Branch", _wizardState.EnableClarification);
                    _wizardState.EnableVoiceOutput = EditorGUILayout.Toggle("Voice Output (Optional)", _wizardState.EnableVoiceOutput);
                    break;
                case 6:
                    EditorGUILayout.LabelField("Step 6: Select Workflow Template & Scene Targets", EditorStyles.boldLabel);
                    _wizardState.TemplateKind = (WorkflowTemplateKind)EditorGUILayout.EnumPopup("Workflow Template", _wizardState.TemplateKind);
                    _wizardState.ProcessName = EditorGUILayout.TextField("Process Name", _wizardState.ProcessName);
                    _wizardState.ScenePath = EditorGUILayout.TextField("Target Scene Path", _wizardState.ScenePath);
                    _wizardState.TargetObjectId = EditorGUILayout.TextField("Target Semantic Object ID", _wizardState.TargetObjectId);
                    _wizardState.ObservedStateKey = EditorGUILayout.TextField("Observed State Key", _wizardState.ObservedStateKey);
                    _wizardState.ObservedStateExpectedValue = EditorGUILayout.TextField("Expected State Value", _wizardState.ObservedStateExpectedValue);
                    break;
                case 7:
                    EditorGUILayout.LabelField("Step 7: Validate Configuration", EditorStyles.boldLabel);
                    if (SetupWizardService.ValidateState(_wizardState, out string valErr))
                    {
                        EditorGUILayout.HelpBox("Configuration is valid.", MessageType.Info);
                    }
                    else
                    {
                        EditorGUILayout.HelpBox(valErr, MessageType.Error);
                    }
                    if (SetupWizardService.DetectExistingConfiguration(_wizardState, out string existingInfo))
                    {
                        EditorGUILayout.HelpBox(existingInfo, MessageType.Warning);
                    }
                    break;
                case 8:
                    EditorGUILayout.LabelField("Step 8: Generate Compatible Scene & Saved Process", EditorStyles.boldLabel);
                    if (GUILayout.Button("Generate Scene & Save Process", GUILayout.Height(30f)))
                    {
                        RunWizardGeneration(openEditor: false);
                    }
                    break;
                case 9:
                    EditorGUILayout.LabelField("Step 9: Open Generated Process in VR Builder Process Editor", EditorStyles.boldLabel);
                    if (GUILayout.Button("Generate (if needed) & Open Process Editor", GUILayout.Height(30f)))
                    {
                        RunWizardGeneration(openEditor: true);
                    }
                    break;
            }

            EditorGUILayout.Space(10);
            EditorGUILayout.BeginHorizontal();
            using (new EditorGUI.DisabledScope(_wizardStep <= 1))
            {
                if (GUILayout.Button("< Previous", GUILayout.Width(100f))) _wizardStep--;
            }
            using (new EditorGUI.DisabledScope(_wizardStep >= 9))
            {
                if (GUILayout.Button("Next >", GUILayout.Width(100f))) _wizardStep++;
            }
            EditorGUILayout.EndHorizontal();
        }

        private void RunWizardGeneration(bool openEditor)
        {
            bool allowOverwrite = false;
            if (SetupWizardService.DetectExistingConfiguration(_wizardState, out string existingInfo))
            {
                allowOverwrite = EditorUtility.DisplayDialog(
                    "Confirm Overwrite",
                    existingInfo + "\n\nOverwrite existing scene/process configuration?",
                    "Overwrite",
                    "Cancel");
                if (!allowOverwrite)
                {
                    SetStatus("Wizard cancelled to preserve existing developer work.", MessageType.Info);
                    return;
                }
            }

            bool ok = SetupWizardService.GenerateSceneAndProcess(_wizardState, allowOverwrite, out string msg, openEditor);
            SetStatus(msg, ok ? MessageType.Info : MessageType.Error);
        }

        private void DrawAiProviders()
        {
            EditorGUILayout.LabelField("AI Providers & Connection Testing", EditorStyles.boldLabel);
            _wizardState.ProviderChoice = (WizardProviderChoice)EditorGUILayout.EnumPopup("Provider Mode", _wizardState.ProviderChoice);
            using (new EditorGUI.DisabledScope(_wizardState.ProviderChoice == WizardProviderChoice.Mock))
            {
                _wizardState.EndpointUrl = EditorGUILayout.TextField("REST Endpoint URL", _wizardState.EndpointUrl);
                _wizardState.BearerEnvVarName = EditorGUILayout.TextField("Bearer Token Env Var", _wizardState.BearerEnvVarName);
            }
            _wizardState.TimeoutSeconds = EditorGUILayout.FloatField("Timeout (Seconds)", _wizardState.TimeoutSeconds);
            _wizardState.KnowledgeBaseId = EditorGUILayout.TextField("Default Knowledge Base ID", _wizardState.KnowledgeBaseId);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Save & Apply Provider"))
            {
                SetupWizardService.SaveNonSensitivePreferences(_wizardState);
                SetupWizardService.ApplyProviderToRuntimeRegistry(_wizardState);
                SetStatus($"Applied {_wizardState.ProviderChoice} provider to AiToolkitRuntimeRegistry.", MessageType.Info);
            }
            using (new EditorGUI.DisabledScope(_isTestingConnection))
            {
                if (GUILayout.Button(_isTestingConnection ? "Testing..." : "Test Connection"))
                {
                    RunConnectionTestAsync();
                }
            }
            EditorGUILayout.EndHorizontal();

            if (_lastConnReport != null)
            {
                EditorGUILayout.Space(6);
                EditorGUILayout.LabelField("Connection Test Report", EditorStyles.boldLabel);
                EditorGUILayout.LabelField("Provider Mode", _lastConnReport.ProviderMode);
                EditorGUILayout.LabelField("Provider Name", _lastConnReport.ProviderName);
                EditorGUILayout.LabelField("Connectivity Succeeded", _lastConnReport.ConnectivitySucceeded.ToString());
                EditorGUILayout.LabelField("Valid AI Response Succeeded", _lastConnReport.ValidAiResponseSucceeded.ToString());
                EditorGUILayout.LabelField("Status", _lastConnReport.Status);
                EditorGUILayout.LabelField("Latency (ms)", _lastConnReport.LatencyMs.ToString("F2"));
                EditorGUILayout.LabelField("Backend Reported Verified", _lastConnReport.BackendReportedVerified.ToString());
                EditorGUILayout.LabelField("Independently Verified", _lastConnReport.IndependentlyVerified.ToString());
                if (!string.IsNullOrEmpty(_lastConnReport.ErrorMessage))
                {
                    EditorGUILayout.HelpBox($"{_lastConnReport.ErrorCode}: {_lastConnReport.ErrorMessage}", MessageType.Warning);
                }
            }
        }

        private async void RunConnectionTestAsync()
        {
            _isTestingConnection = true;
            try
            {
                _lastConnReport = await ProviderConnectionTester.TestAsync(
                    _wizardState.ProviderChoice == WizardProviderChoice.Mock,
                    _wizardState.EndpointUrl,
                    _wizardState.TimeoutSeconds,
                    _wizardState.KnowledgeBaseId,
                    _wizardState.BearerEnvVarName,
                    cancellationToken: CancellationToken.None);
                SetStatus($"Connection test finished ({_lastConnReport.ProviderMode}): {_lastConnReport.Status}", _lastConnReport.ValidAiResponseSucceeded ? MessageType.Info : MessageType.Warning);
            }
            finally
            {
                _isTestingConnection = false;
                Repaint();
            }
        }

        private void DrawKnowledgeBase()
        {
            EditorGUILayout.LabelField("Knowledge Base", EditorStyles.boldLabel);
            _wizardState.KnowledgeBaseId = EditorGUILayout.TextField("Knowledge Base ID", _wizardState.KnowledgeBaseId);
            EditorGUILayout.LabelField("Registered Knowledge Provider", AiToolkitRuntimeRegistry.KnowledgeProvider?.GetType().Name ?? "None (Using backend retrieval or sample InMemoryKnowledgeProvider)");
        }

        private void DrawXrContext()
        {
            EditorGUILayout.LabelField("XR Context Engineering", EditorStyles.boldLabel);
            SemanticSceneObject[] sceneObjects = FindObjectsByType<SemanticSceneObject>(FindObjectsSortMode.None);
            EditorGUILayout.LabelField("SemanticSceneObjects in Active Scene", sceneObjects.Length.ToString());
            foreach (SemanticSceneObject obj in sceneObjects)
            {
                EditorGUILayout.LabelField($"- {obj.SemanticId}", $"Scope={obj.ResolvedScopeKey}");
            }
            if (sceneObjects.Length == 0)
            {
                EditorGUILayout.HelpBox("No SemanticSceneObject components in the active scene. Add SemanticSceneObject to scene GameObjects or run a sample scene.", MessageType.Info);
            }
        }

        private void DrawWorkflowTemplates()
        {
            EditorGUILayout.LabelField("Workflow Templates & Graph Layout", EditorStyles.boldLabel);
            _templateKind = (WorkflowTemplateKind)EditorGUILayout.EnumPopup("Template", _templateKind);
            _templateConfig.ProcessName = EditorGUILayout.TextField("Process Name", _templateConfig.ProcessName);
            _templateConfig.SessionId = EditorGUILayout.TextField("Session ID", _templateConfig.SessionId);
            _templateConfig.KnowledgeBaseId = EditorGUILayout.TextField("Knowledge Base ID", _templateConfig.KnowledgeBaseId);
            _templateConfig.Question = EditorGUILayout.TextField("Question", _templateConfig.Question);
            _templateConfig.ProposedActionId = EditorGUILayout.TextField("Proposed Action ID", _templateConfig.ProposedActionId);
            _templateConfig.TargetObjectId = EditorGUILayout.TextField("Target Object ID", _templateConfig.TargetObjectId);
            _templateConfig.ObservedStateKey = EditorGUILayout.TextField("Observed State Key", _templateConfig.ObservedStateKey);
            _templateConfig.ObservedStateExpectedValue = EditorGUILayout.TextField("Expected State Value", _templateConfig.ObservedStateExpectedValue);
            _templateConfig.EnableClarification = EditorGUILayout.Toggle("Include Clarification Branch", _templateConfig.EnableClarification);
            _templateConfig.EnableVoiceOutput = EditorGUILayout.Toggle("Include Voice Output", _templateConfig.EnableVoiceOutput);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Generate & Save Process", GUILayout.Height(28f)))
            {
                if (!WorkflowTemplateFactory.ValidateConfig(_templateKind, _templateConfig, out string err))
                {
                    SetStatus(err, MessageType.Error);
                    return;
                }
                if (ProcessAssetUtils.DoesProcessAssetExist(_templateConfig.ProcessName) &&
                    !EditorUtility.DisplayDialog("Overwrite Process?", $"Process '{_templateConfig.ProcessName}' already exists. Overwrite?", "Overwrite", "Cancel"))
                {
                    return;
                }
                IProcess proc = WorkflowTemplateFactory.CreateProcess(_templateKind, _templateConfig);
                ProcessAssetManager.Save(proc);
                if (RuntimeConfigurator.Exists)
                {
                    RuntimeConfigurator.Instance.SetSelectedProcess(ProcessAssetUtils.GetProcessAssetPath(proc.Data.Name));
                    EditorUtility.SetDirty(RuntimeConfigurator.Instance);
                }
                AssetDatabase.Refresh();
                SetStatus($"Generated & saved '{proc.Data.Name}' with non-overlapping layout.", MessageType.Info);
            }
            if (GUILayout.Button("Arrange Active Process Layout", GUILayout.Height(28f)))
            {
                ProcessGraphAutoLayout.ArrangeActiveProcessLayout();
                SetStatus("Arranged active process layout.", MessageType.Info);
            }
            if (GUILayout.Button("Open Process Editor", GUILayout.Height(28f)))
            {
                TryOpenProcessEditor();
            }
            EditorGUILayout.EndHorizontal();
        }

        private void DrawEvaluationDashboard()
        {
            EditorGUILayout.LabelField("AI Evaluation Dashboard", EditorStyles.boldLabel);
            _inspectSessionId = EditorGUILayout.TextField("Session ID to Collect", _inspectSessionId);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Collect Session Evaluation Result"))
            {
                if (AiSessionManager.TryGetSession(_inspectSessionId, out AiSessionContext ctx) && ctx.LastEvaluationResult != null)
                {
                    _recordedEvaluations.Add(ctx.LastEvaluationResult);
                    _lastEvalReport = new EvaluationRunner().BuildReport(AiToolkitRuntimeRegistry.ActiveEvaluationProfile, _recordedEvaluations);
                    SetStatus($"Collected evaluation result from '{_inspectSessionId}'.", MessageType.Info);
                }
                else
                {
                    SetStatus($"No recorded EvaluationResult found for session '{_inspectSessionId}'. Run a sample or evaluation step first.", MessageType.Warning);
                }
            }
            if (GUILayout.Button("Export JSON & CSV") && _lastEvalReport != null)
            {
                string path = EditorUtility.SaveFilePanel("Export Evaluation JSON", Application.dataPath, "evaluation_report", "json");
                if (!string.IsNullOrEmpty(path))
                {
                    File.WriteAllText(path, _lastEvalReport.ToJson());
                    File.WriteAllText(Path.ChangeExtension(path, ".csv"), _lastEvalReport.ToCsv());
                    SetStatus($"Exported JSON & CSV to '{path}'.", MessageType.Info);
                }
            }
            EditorGUILayout.EndHorizontal();

            if (_lastEvalReport == null || _lastEvalReport.Results.Count == 0)
            {
                EditorGUILayout.HelpBox("No evaluation results collected yet. Execute a workflow in Play Mode and click 'Collect Session Evaluation Result'.", MessageType.Info);
                return;
            }

            EditorGUILayout.LabelField("Overall Metrics (Executed)", EditorStyles.boldLabel);
            foreach (EvaluationMetric m in _lastEvalReport.Metrics)
            {
                EditorGUILayout.LabelField(m.Name, $"{m.Value:F3} ({m.Numerator}/{m.Denominator})");
            }
            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField("Separated By Mode (mock / controlled_rest / live)", EditorStyles.boldLabel);
            foreach (KeyValuePair<string, List<EvaluationMetric>> kv in _lastEvalReport.MetricsByMode)
            {
                EvaluationMetric passM = kv.Value.FirstOrDefault(x => x.Name == "test_pass_rate");
                EditorGUILayout.LabelField($"Mode: {kv.Key}", passM != null ? $"pass_rate={passM.Value:F3} ({passM.Numerator}/{passM.Denominator})" : "N/A");
            }
        }

        private void DrawRuntimeInspector()
        {
            EditorGUILayout.LabelField("Runtime Request / Response Inspector & Diagnostics", EditorStyles.boldLabel);
            _inspectSessionId = EditorGUILayout.TextField("Inspect Session ID", _inspectSessionId);

            if (AiSessionManager.TryGetSession(_inspectSessionId, out AiSessionContext sess))
            {
                EditorGUILayout.LabelField("Active Request ID", sess.ActiveRequestId ?? "None");
                EditorGUILayout.LabelField("Provider", AiToolkitRuntimeRegistry.Provider?.ProviderName ?? "Unknown");
                EditorGUILayout.LabelField("Current Step", sess.ActiveStepId ?? "None");
                EditorGUILayout.LabelField("Status", sess.LastStatus.ToString());
                EditorGUILayout.LabelField("Context ID", sess.LastContextSnapshot?.ContextId ?? "None");
                EditorGUILayout.LabelField("Knowledge Base ID", sess.LastContextSnapshot?.KnowledgeBaseId ?? "None");
                EditorGUILayout.LabelField("Answer", sess.LastResponse?.Answer ?? string.Empty);
                EditorGUILayout.LabelField("Clarification Question", sess.LastResponse?.ClarificationQuestion ?? string.Empty);
                EditorGUILayout.LabelField("Citations Count", (sess.LastResponse?.Citations?.Count ?? 0).ToString());
                EditorGUILayout.LabelField("Proposed Actions Count", (sess.LastResponse?.GuidanceActions?.Count ?? 0).ToString());
                EditorGUILayout.LabelField("Latency (ms)", (sess.LastResponse?.LatencyMs ?? 0).ToString("F2"));
                EditorGUILayout.LabelField("BackendReportedVerified", (sess.LastValidation?.BackendReportedVerified ?? false).ToString());
                EditorGUILayout.LabelField("IndependentlyVerified", (sess.LastValidation?.IndependentlyVerified ?? false).ToString());
            }
            else
            {
                EditorGUILayout.HelpBox($"Session '{_inspectSessionId}' is not active. Enter Play Mode or run a workflow.", MessageType.Info);
            }

            EditorGUILayout.Space(6);
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("Redacted Diagnostics Log", EditorStyles.boldLabel);
            if (GUILayout.Button("Clear", GUILayout.Width(70f)))
            {
                ToolkitDiagnosticRegistry.Reset();
            }
            EditorGUILayout.EndHorizontal();
            _diagScroll = EditorGUILayout.BeginScrollView(_diagScroll, GUILayout.Height(150f));
            foreach (DiagnosticEvent ev in ToolkitDiagnosticRegistry.GetEventsSnapshot())
            {
                EditorGUILayout.LabelField($"[{ev.TimestampUtc:HH:mm:ss}] {ev.Source}: {ev.Message}");
            }
            EditorGUILayout.EndScrollView();
        }

        private void DrawSamples()
        {
            EditorGUILayout.LabelField("Public Cross-Domain Samples", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Import 'Cross-Domain Public Samples' from Package Manager, then use XR AI Toolkit > Samples to generate and run scenes.", MessageType.Info);
            if (GUILayout.Button("Generate Public Sample Scenes (Menu)"))
            {
                EditorApplication.ExecuteMenuItem("XR AI Toolkit/Samples/Generate Public Sample Scenes");
            }
            if (GUILayout.Button("Generate Editor-Ready Authoring Demo (Menu)"))
            {
                EditorApplication.ExecuteMenuItem("XR AI Toolkit/Samples/Generate Editor-Ready Authoring Demo");
            }
        }

        private void DrawDocumentation()
        {
            EditorGUILayout.LabelField("Built-In Quick Start & Reference", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "1. Install Unity 6000.3.5f2, VR Builder 5.9.0, Process Engine 1.0.0.\n" +
                "2. Open Tools > XR AI Toolkit > Setup Wizard and select Mock or REST.\n" +
                "3. Generate a scene + saved process using a Workflow Template.\n" +
                "4. Open Window > VR Builder > Process Editor to inspect/edit nodes.\n" +
                "5. Press Play to test AI guidance, action guardrails, and observed-state validation.",
                MessageType.None);
            EditorGUILayout.LabelField("Supported Versions", "Unity 6000.3.5f2 | VR Builder 5.9.0 | Process Engine 1.0.0");
            EditorGUILayout.LabelField("Known Limitations", "Live mic & Quest 3 IL2CPP not tested in batchmode; credentials use env vars only.");
        }

        private void TryOpenProcessEditor()
        {
            if (!RuntimeConfigurator.Exists || RuntimeConfiguratorEditor.IsProcessListEmpty())
            {
                SetStatus("Process Editor requires a RuntimeConfigurator in the scene and at least one saved process. Use Quick Start or Workflow Templates first.", MessageType.Warning);
                return;
            }
            string selected = RuntimeConfigurator.Instance.GetSelectedProcess();
            if (!string.IsNullOrEmpty(selected))
            {
                GlobalEditorHandler.SetCurrentProcess(ProcessAssetUtils.GetProcessNameFromPath(selected));
            }
            GlobalEditorHandler.StartEditingProcess();
        }

        private void SetStatus(string msg, MessageType type)
        {
            _statusMessage = msg;
            _statusType = type;
        }
    }
}
