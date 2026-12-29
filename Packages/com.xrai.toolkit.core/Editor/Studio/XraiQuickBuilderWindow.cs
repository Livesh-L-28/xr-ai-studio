using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using XRAI.Toolkit.Runtime.Configuration;
using XRAI.Toolkit.Runtime.Extensibility;
using XRAI.Toolkit.Runtime.Providers;
using XRAI.Toolkit.Runtime.Templates;
using XRAI.Toolkit.Runtime.Tools;
using XRAI.Toolkit.Runtime.Vision;
using XRAI.Toolkit.Runtime.Workflow;

namespace XRAI.Toolkit.Studio.Editor
{
    /// <summary>
    /// XR AI Studio 2.0 Home & Quick Builder window.
    /// Integrates ApplicationTemplateRegistry, NaturalLanguageWorkflowGenerator,
    /// WorkflowNodeSchemaRegistry validation, and XraiApplicationAsset creation.
    /// </summary>
    public sealed class XraiQuickBuilderWindow : EditorWindow
    {
        private Vector2 _scroll;
        private int _selectedTab;
        private static readonly string[] Tabs = { "Quick Builder", "Templates (13)", "Providers & Cost", "Tools & MCP", "Vision" };
        private string _nlPrompt = "Create a document assistant that answers questions from service manuals";
        private WorkflowGenerationProposal _lastProposal;
        private string _statusMessage = string.Empty;
        private TokenUsageAndCostTracker _costTracker => WorkflowRunner.GlobalCostTracker;
        private XraiToolRegistry _toolRegistry => WorkflowRunner.GlobalToolRegistry;

        [MenuItem("Tools/XR AI Toolkit/Quick Builder (2.0)")]
        public static void ShowWindow()
        {
            var win = GetWindow<XraiQuickBuilderWindow>("XR AI Quick Builder");
            win.minSize = new Vector2(680, 520);
            win.Show();
        }

        private void OnGUI()
        {
            _scroll = EditorGUILayout.BeginScrollView(_scroll);

            EditorGUILayout.LabelField("XR AI Studio 2.0 — Home & Quick Builder", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Create AI applications from verified templates or describe an application in natural language. " +
                "All proposed workflows are strictly validated against WorkflowComponentRegistry before applying.",
                MessageType.Info);

            EditorGUILayout.Space(6);
            _selectedTab = GUILayout.Toolbar(_selectedTab, Tabs);
            EditorGUILayout.Space(8);

            switch (_selectedTab)
            {
                case 0: DrawNaturalLanguageSection(); break;
                case 1: DrawTemplatesSection(); break;
                case 2: DrawProviderSummarySection(); break;
                case 3: DrawToolsAndMcpSection(); break;
                case 4: DrawVisionSection(); break;
            }

            if (!string.IsNullOrEmpty(_statusMessage))
            {
                EditorGUILayout.Space(8);
                EditorGUILayout.HelpBox(_statusMessage, MessageType.None);
            }

            EditorGUILayout.EndScrollView();
        }

        private void DrawNaturalLanguageSection()
        {
            EditorGUILayout.LabelField("Generate from Natural Language", EditorStyles.boldLabel);
            _nlPrompt = EditorGUILayout.TextArea(_nlPrompt, GUILayout.Height(52));

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Propose Workflow (Deterministic Match)", GUILayout.Height(28)))
            {
                try
                {
                    _lastProposal = NaturalLanguageWorkflowGenerator.ProposeFromPrompt(_nlPrompt);
                    _statusMessage = $"Proposed '{_lastProposal.SelectedTemplateId}' via {_lastProposal.GenerationMode}. Valid={_lastProposal.IsApprovedForApply}.";
                }
                catch (Exception ex)
                {
                    _statusMessage = $"Error: {ex.Message}";
                }
            }
            if (GUILayout.Button("Open Visual Workflow Studio", GUILayout.Height(28)))
            {
                XraiMainWorkspaceWindow.ShowWindow();
            }
            EditorGUILayout.EndHorizontal();

            if (_lastProposal != null)
            {
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                EditorGUILayout.LabelField($"Proposal: {_lastProposal.ProposedGraph?.WorkflowName}", EditorStyles.boldLabel);
                EditorGUILayout.LabelField($"Mode: {_lastProposal.GenerationMode} | Nodes: {_lastProposal.ProposedGraph?.Nodes?.Count ?? 0} | Valid: {_lastProposal.IsApprovedForApply}");
                foreach (var r in _lastProposal.Rationale)
                    EditorGUILayout.LabelField("• " + r, EditorStyles.wordWrappedMiniLabel);

                if (_lastProposal.ValidationReport != null && _lastProposal.ValidationReport.Issues.Count > 0)
                {
                    foreach (var issue in _lastProposal.ValidationReport.Issues)
                        EditorGUILayout.HelpBox($"[{issue.Severity}] {issue.Code}: {issue.Message}",
                            issue.Severity == "Error" ? MessageType.Error : MessageType.Warning);
                }

                using (new EditorGUI.DisabledScope(!_lastProposal.IsApprovedForApply))
                {
                    if (GUILayout.Button("Open Proposed Workflow in Studio"))
                        OpenGraphInStudio(_lastProposal.ProposedGraph);
                }
                EditorGUILayout.EndVertical();
            }
        }

        private void DrawTemplatesSection()
        {
            EditorGUILayout.LabelField("Application Templates (13 Registered)", EditorStyles.boldLabel);
            var templates = ApplicationTemplateRegistry.GetAll();
            foreach (var tpl in templates)
            {
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.LabelField($"{tpl.DisplayName}  [{tpl.Category}]", EditorStyles.boldLabel);
                if (tpl.IsAvailable)
                {
                    if (GUILayout.Button("Open Workflow", GUILayout.Width(120)))
                    {
                        var graph = ApplicationTemplateRegistry.Build(tpl.TemplateId);
                        var report = WorkflowNodeSchemaRegistry.ValidateGraph(graph);
                        if (report.IsValid)
                            OpenGraphInStudio(graph);
                        else
                            _statusMessage = $"Template '{tpl.TemplateId}' failed validation with {report.ErrorCount} error(s).";
                    }
                    if (GUILayout.Button("Create Asset", GUILayout.Width(100)))
                    {
                        CreateApplicationAsset(tpl);
                    }
                }
                else
                {
                    GUILayout.Label("Unavailable", EditorStyles.miniLabel, GUILayout.Width(100));
                }
                EditorGUILayout.EndHorizontal();

                EditorGUILayout.LabelField(tpl.Description, EditorStyles.wordWrappedMiniLabel);
                if (!tpl.IsAvailable)
                    EditorGUILayout.LabelField($"Reason: {tpl.UnavailableReason}", EditorStyles.miniLabel);
                EditorGUILayout.EndVertical();
            }
        }

        private void DrawProviderSummarySection()
        {
            EditorGUILayout.LabelField("Registered Provider Capabilities", EditorStyles.boldLabel);
            foreach (var cap in XraiCapabilityCatalog.GetAll())
            {
                EditorGUILayout.LabelField(
                    $"• {cap.DisplayName} ({cap.ProviderId}) — Streaming:{cap.SupportsStreaming}, Tools:{cap.SupportsToolCalling}, Vision:{cap.SupportsVision}, Local:{cap.IsLocal}",
                    EditorStyles.miniLabel);
            }
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("Token Usage & Cost Tracker (Session)", EditorStyles.boldLabel);
            EditorGUILayout.LabelField($"Total Tokens: {_costTracker.GetTotalTokens()} | Estimated Cost: ${_costTracker.GetTotalCostUsd():F4} | Within Budget: {_costTracker.IsWithinBudget()}");
            EditorGUILayout.LabelField($"Recorded Requests: {_costTracker.GetRecords().Count}", EditorStyles.miniLabel);
        }

        private void DrawToolsAndMcpSection()
        {
            EditorGUILayout.LabelField("Tools & MCP Registry", EditorStyles.boldLabel);
            var tools = _toolRegistry.ListTools();
            EditorGUILayout.HelpBox(
                $"Registered tools: {tools.Count}. Audit log entries: {_toolRegistry.GetAuditLog().Count}. " +
                "All sensitive tools require explicit allowlisting and human confirmation.",
                MessageType.Info);
            foreach (var t in tools)
            {
                EditorGUILayout.LabelField($"• {t.DisplayName} ({t.ToolId}) [{t.Kind}] — Confirm:{t.RequiresHumanConfirmation}", EditorStyles.miniLabel);
            }
        }

        private void DrawVisionSection()
        {
            EditorGUILayout.LabelField("Vision & Spatial Grounding", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Interchangeable IVisionProvider contracts and SpatialGroundingLabelMap are compiled into core. " +
                "No model weights are bundled. Connect an optional external YOLO/VLM/OCR service to enable live inference.",
                MessageType.Warning);
        }

        private void OpenGraphInStudio(WorkflowGraph graph)
        {
            if (graph == null) return;
            var win = XraiMainWorkspaceWindow.ShowWindow();
            string tmp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"xrai_qb_{Guid.NewGuid():N}.json");
            System.IO.File.WriteAllText(tmp, graph.ToJson());
            win.LoadWorkflowFromPath(tmp);
            if (System.IO.File.Exists(tmp)) System.IO.File.Delete(tmp);
            _statusMessage = $"Opened '{graph.WorkflowName}' in Visual Workflow Studio.";
        }

        private void CreateApplicationAsset(ApplicationTemplateDefinition tpl)
        {
            string path = EditorUtility.SaveFilePanelInProject(
                "Create XR AI Application Asset",
                $"XraiApp_{tpl.TemplateId}",
                "asset",
                "Save reusable XR AI Studio Application Asset");
            if (string.IsNullOrWhiteSpace(path)) return;

            try
            {
                var asset = CreateApplicationAssetAtPath(tpl, path);
                Selection.activeObject = asset;
                _statusMessage = $"Created XraiApplicationAsset at {path}.";
            }
            catch (Exception ex)
            {
                _statusMessage = "Application asset was not created: " + ex.Message;
            }
        }

        /// <summary>Creates a reusable, template-backed application asset at a caller-selected project path.</summary>
        public static XraiApplicationAsset CreateApplicationAssetAtPath(ApplicationTemplateDefinition template, string assetPath)
        {
            if (template == null || string.IsNullOrWhiteSpace(template.TemplateId) || string.IsNullOrWhiteSpace(assetPath))
                throw new ArgumentException("An available registered template and an Assets-relative path are required.");
            if (!assetPath.StartsWith("Assets/", StringComparison.Ordinal) || assetPath.Contains("..") ||
                !assetPath.EndsWith(".asset", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Application assets must use a project-relative Assets/*.asset path.");
            if (!ApplicationTemplateRegistry.TryGet(template.TemplateId, out var registered) || !registered.IsAvailable)
                throw new InvalidOperationException("The requested application template is not registered and available.");
            if (AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(assetPath) != null)
                throw new InvalidOperationException("An asset already exists at the requested path.");
            string directory = Path.GetDirectoryName(assetPath)?.Replace('\\', '/');
            if (string.IsNullOrWhiteSpace(directory) || !AssetDatabase.IsValidFolder(directory))
                throw new InvalidOperationException("Create the destination Assets folder before creating the application.");

            var asset = ScriptableObject.CreateInstance<XraiApplicationAsset>();
            try
            {
                asset.DisplayName = registered.DisplayName;
                asset.TemplateId = registered.TemplateId;
                asset.Description = registered.Description;
                asset.EmbeddedWorkflowJson = ApplicationTemplateRegistry.Build(registered.TemplateId).ToJson();
                AssetDatabase.CreateAsset(asset, assetPath);
                AssetDatabase.SaveAssets();
                return asset;
            }
            catch
            {
                if (asset != null) UnityEngine.Object.DestroyImmediate(asset);
                throw;
            }
        }
    }
}
