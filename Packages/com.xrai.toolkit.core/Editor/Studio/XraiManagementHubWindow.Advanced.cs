using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using XRAI.Toolkit.Runtime.Agents;
using XRAI.Toolkit.Runtime;
using XRAI.Toolkit.Runtime.Configuration;
using XRAI.Toolkit.Runtime.Evaluation;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Safety;
using XRAI.Toolkit.Runtime.Templates;
using XRAI.Toolkit.Runtime.Tools;
using XRAI.Toolkit.Runtime.Workflow;

namespace XRAI.Toolkit.Studio.Editor
{
    public sealed partial class XraiManagementHubWindow
    {
        [SerializeField] private LlmProviderProfileAsset _managedModel;
        [SerializeField] private XraiAgentManagerProfileAsset _managedAgents;
        [SerializeField] private XraiToolPolicyProfileAsset _managedPolicy;
        [SerializeField] private XraiVisionManagerProfileAsset _managedVision;
        [SerializeField] private XraiEvaluationManagerProfileAsset _managedEvaluation;
        [SerializeField] private KnowledgeBaseProfileAsset _managedKnowledge;
        [SerializeField] private string _managementPrompt = "Describe the available capabilities concisely.";
        [SerializeField] private string _managementImagePath = "";
        [SerializeField] private string _managementDocumentPath = "";
        [SerializeField] private string _managementToolId = "";
        [SerializeField] private string _managementToolParameters = "{}";
        [SerializeField] private bool _managementDryRun = true;
        [SerializeField] private string _securitySample = "";
        private bool _managerBusy;
        private string _lastManagementResult = "No manager operation has executed.";
        private EvaluationReport _lastEvaluationReport;

        private void SelectManagedProfile<T>(string label, T selected, Action<T> assign) where T : UnityEngine.Object
        {
            var field = new ObjectField(label) { objectType = typeof(T), value = selected, allowSceneObjects = false };
            field.RegisterValueChangedCallback(e => { assign(e.newValue as T); _lastManagementResult = "Configuration selected; execution has not been verified."; RebuildContent(); });
            _content.Add(field);
            if (selected != null) _content.Add(new Button(() => { Selection.activeObject = selected; EditorGUIUtility.PingObject(selected); }) { text = "Edit Saved Configuration" });
        }

        private void ManagerPrompt()
        {
            var prompt = new TextField("Input / Task") { value = _managementPrompt, multiline = true };
            prompt.RegisterValueChangedCallback(e => _managementPrompt = e.newValue);
            _content.Add(prompt);
        }

        private void ManagerResult()
        {
            _content.Add(new TextField("Latest Actual Operation Result") { value = _lastManagementResult, multiline = true, isReadOnly = true });
            _content.Add(new Button(() =>
            {
                _providerChecksLifetime?.Cancel(); _providerChecksLifetime?.Dispose();
                _providerChecksLifetime = new CancellationTokenSource();
                SetStatus("Manager cancellation requested. A provider/tool must cooperate to stop its own work.");
            }) { text = "Cancel Active Manager Operation" });
        }

        private async void RunManagerOperation(Button button, Func<CancellationToken, Task<string>> execute)
        {
            if (_managerBusy) { SetStatus("A manager operation is already running.", true); return; }
            _managerBusy = true; button.SetEnabled(false);
            try
            {
                if (_providerChecksLifetime == null) _providerChecksLifetime = new CancellationTokenSource();
                string output = await execute(_providerChecksLifetime.Token);
                if (this == null) return;
                _lastManagementResult = ToolkitDiagnosticRegistry.RedactSensitive(output ?? "No operation result.");
                SetStatus("Manager operation completed; inspect its actual result and verification scope.");
            }
            catch (OperationCanceledException) { if (this != null) { _lastManagementResult = "Operation cancelled."; SetStatus(_lastManagementResult, true); } }
            catch (Exception exception) { if (this != null) { _lastManagementResult = ToolkitDiagnosticRegistry.RedactSensitive(exception.Message); SetStatus(_lastManagementResult, true); } }
            finally { _managerBusy = false; if (this != null) { button.SetEnabled(true); RebuildContent(); } }
        }

        private Button ExecuteButton(string label, Func<CancellationToken, Task<string>> execute)
        {
            Button button = null;
            button = new Button(() => RunManagerOperation(button, execute)) { text = label };
            button.SetEnabled(!_managerBusy);
            _content.Add(button);
            return button;
        }

        private void RenderModelManagerTab()
        {
            AddHeader("AI Model Manager", "Select a saved provider/model profile, discover actual availability, and run inference. Mock results remain explicitly mock.");
            SelectManagedProfile("Model / Provider Profile", _managedModel, value => _managedModel = value);
            ManagerPrompt();
            ExecuteButton("Discover Configured Model", async token =>
                JsonConvert.SerializeObject(await XraiManagementOperations.DiscoverProviderModelsAsync(XraiAdvancedManagementOperations.SnapshotProvider(_managedModel), token), Formatting.Indented));
            ExecuteButton("Execute Actual Inference", async token =>
                JsonConvert.SerializeObject(await XraiAdvancedManagementOperations.QueryProviderAsync(XraiAdvancedManagementOperations.SnapshotProvider(_managedModel), _managementPrompt, token), Formatting.Indented));
            _content.Add(new Button(() => ShowTab(HubTab.AiProviders)) { text = "Create / Edit Provider Profiles" });
            ManagerResult();
        }

        private void RenderAgentManagerTab()
        {
            AddHeader("Agent Manager", "Create provider-backed roles from reusable templates, persist them in an agent profile, and run bounded agent workflows.");
            RenderProfileListSection<XraiAgentManagerProfileAsset>("+ New Agent Manager Profile");
            SelectManagedProfile("Agent Configuration", _managedAgents, value => _managedAgents = value);
            var templates = AgentTemplateRegistry.GetAll().OrderBy(template => template.DisplayName, StringComparer.Ordinal).ToList();
            if (templates.Count > 0)
            {
                string selectedTemplateId = templates[0].TemplateId;
                var templateField = new DropdownField("Reusable Agent Template", templates.Select(template => template.DisplayName).ToList(), 0);
                templateField.RegisterValueChangedCallback(change =>
                {
                    var selected = templates.FirstOrDefault(template => string.Equals(template.DisplayName, change.newValue, StringComparison.Ordinal));
                    if (selected != null) selectedTemplateId = selected.TemplateId;
                });
                _content.Add(templateField);
                _content.Add(new Button(() =>
                {
                    if (_managedAgents == null) { SetStatus("Select or create a saved Agent Manager profile first.", true); return; }
                    try
                    {
                        Undo.RecordObject(_managedAgents, "Add Reusable Agent Template");
                        var added = XraiAdvancedManagementOperations.AddAgentTemplateRole(_managedAgents, selectedTemplateId);
                        EditorUtility.SetDirty(_managedAgents);
                        AssetDatabase.SaveAssets();
                        _lastManagementResult = "Added " + added.role + " (" + added.agentId + ") to the saved agent profile.";
                        SetStatus(_lastManagementResult);
                        RebuildContent();
                    }
                    catch (Exception exception) { SetStatus(ToolkitDiagnosticRegistry.RedactSensitive(exception.Message), true); }
                }) { text = "Add Template Role to Saved Profile" });
            }
            ManagerPrompt();
            ExecuteButton("Run Configured Agents", async token => JsonConvert.SerializeObject(await XraiAdvancedManagementOperations.RunAgentsAsync(_managedAgents, _managementPrompt, token), Formatting.Indented));
            ManagerResult();
        }

        private void RenderToolsManagerTab()
        {
            AddHeader("Tools & MCP Manager", "Inspect the host runtime registry, apply a saved explicit allowlist, invoke registered tools and inspect audit decisions. Handlers are registered through the public SDK.");
            RenderProfileListSection<XraiToolPolicyProfileAsset>("+ New Tool Policy Profile");
            SelectManagedProfile("Tool Policy", _managedPolicy, value => _managedPolicy = value);
            _content.Add(new Button(() =>
            {
                try { int count = XraiAdvancedManagementOperations.ApplyToolPolicy(_managedPolicy, WorkflowRunner.GlobalToolRegistry); SetStatus("Applied saved policy to " + count + " allowed host tools."); RebuildContent(); }
                catch (Exception exception) { SetStatus(ToolkitDiagnosticRegistry.RedactSensitive(exception.Message), true); }
            }) { text = "Apply Saved Runtime Tool Policy" });
            var registry = WorkflowRunner.GlobalToolRegistry;
            foreach (var tool in registry?.ListTools() ?? Array.Empty<XraiToolDescriptor>())
                _content.Add(new Label(tool.ToolId + " | " + tool.Kind + " | Allowed=" + registry.IsExecutionAllowed(tool.ToolId) + " | Confirmation=" + tool.RequiresHumanConfirmation));
            var id = new TextField("Registered Tool ID") { value = _managementToolId };
            id.RegisterValueChangedCallback(e => _managementToolId = e.newValue); _content.Add(id);
            var parameters = new TextField("Parameters JSON") { value = _managementToolParameters, multiline = true };
            parameters.RegisterValueChangedCallback(e => _managementToolParameters = e.newValue); _content.Add(parameters);
            var dry = new Toggle("Dry Run") { value = _managementDryRun };
            dry.RegisterValueChangedCallback(e => _managementDryRun = e.newValue); _content.Add(dry);
            ExecuteButton("Invoke Registered Tool", async token =>
            {
                string selectedId = _managementToolId, arguments = _managementToolParameters;
                bool isDry = _managementDryRun;
                var descriptor = registry?.ListTools().FirstOrDefault(tool => string.Equals(tool.ToolId, selectedId, StringComparison.OrdinalIgnoreCase));
                bool confirmed = !isDry && descriptor?.RequiresHumanConfirmation == true &&
                    EditorUtility.DisplayDialog("Approve This Tool Invocation", "Tool: " + selectedId + "\nArguments:\n" + ToolkitDiagnosticRegistry.RedactSensitive(arguments), "Approve This Call", "Deny");
                return JsonConvert.SerializeObject(await XraiAdvancedManagementOperations.InvokeToolAsync(registry, selectedId, arguments, isDry, confirmed, token), Formatting.Indented);
            });
            _content.Add(new Label("Audit entries: " + (registry?.GetAuditLog().Count ?? 0)));
            foreach (var audit in (registry?.GetAuditLog() ?? Array.Empty<XraiToolAuditEntry>()).Reverse().Take(10))
                _content.Add(new Label(ToolkitDiagnosticRegistry.RedactSensitive(audit.ToolId + " | success=" + audit.Succeeded + " | denied=" + audit.Rejected + " | " + audit.Reason)));
            ManagerResult();
        }

        private void RenderVisionManagerTab()
        {
            AddHeader("Vision & Multimodal Manager", "Execute an actual configured image inference service and inspect detections/OCR. Camera/video capture and model-specific segmentation acceptance remain required separately.");
            RenderProfileListSection<XraiVisionManagerProfileAsset>("+ New Vision Manager Profile");
            SelectManagedProfile("Vision Configuration", _managedVision, value => _managedVision = value);
            _content.Add(new Label("Image: " + _managementImagePath));
            _content.Add(new Button(() => { string path = EditorUtility.OpenFilePanel("Choose Inference Image", "", "png,jpg,jpeg"); if (!string.IsNullOrWhiteSpace(path)) { _managementImagePath = path; RebuildContent(); } }) { text = "Choose Image" });
            ManagerPrompt();
            ExecuteButton("Analyze Actual Image", async token =>
            {
                string extension = Path.GetExtension(_managementImagePath).ToLowerInvariant();
                if (extension != ".png" && extension != ".jpg" && extension != ".jpeg") throw new ArgumentException("Select a PNG or JPEG input image.");
                byte[] image = File.ReadAllBytes(_managementImagePath);
                return JsonConvert.SerializeObject(await XraiAdvancedManagementOperations.AnalyzeImageAsync(_managedVision, image, extension == ".png" ? "image/png" : "image/jpeg", _managementPrompt, token), Formatting.Indented);
            });
            ManagerResult();
        }

        private void RenderEvaluationManagerTab()
        {
            AddHeader("Evaluation Manager", "Load a saved dataset/provider configuration, run each case against the selected provider and export actual per-case results. Status evaluation does not establish semantic answer quality.");
            RenderProfileListSection<XraiEvaluationManagerProfileAsset>("+ New Evaluation Manager Profile");
            SelectManagedProfile("Evaluation Configuration", _managedEvaluation, value => _managedEvaluation = value);
            ExecuteButton("Execute Dataset Evaluation", async token =>
            {
                if (_managedEvaluation == null || _managedEvaluation.datasetJson == null) throw new ArgumentException("Select an evaluation profile and JSON dataset asset.");
                var options = XraiAdvancedManagementOperations.SnapshotProvider(_managedEvaluation.provider, _managedEvaluation.systemPrompt);
                var cases = XraiAdvancedManagementOperations.ParseDataset(_managedEvaluation.datasetJson.text, _managedEvaluation.maxCases);
                _lastEvaluationReport = await XraiAdvancedManagementOperations.EvaluateDatasetAsync(options, cases, token);
                return _lastEvaluationReport.ToJson();
            });
            _content.Add(new Button(() =>
            {
                if (_lastEvaluationReport == null) { SetStatus("Execute a dataset evaluation before export.", true); return; }
                string path = EditorUtility.SaveFilePanel("Export Actual Evaluation", "", "xrai-evaluation.json", "json");
                if (!string.IsNullOrWhiteSpace(path))
                {
                    try { File.WriteAllText(path, ToolkitDiagnosticRegistry.RedactSensitive(_lastEvaluationReport.ToJson())); SetStatus("Exported the actual evaluation report."); }
                    catch (Exception exception) { SetStatus(ToolkitDiagnosticRegistry.RedactSensitive(exception.Message), true); }
                }
            }) { text = "Export Last Evaluation JSON" });
            ManagerResult();
        }

        private void RenderSecurityManagerTab()
        {
            AddHeader("Security & Governance Manager", "Saved explicit tool permissions and diagnostic policy, runtime audit decisions, and best-effort prompt-injection inspection. No claim of complete prompt-injection protection.");
            RenderActionsTab();
            SelectManagedProfile("Runtime Security Policy", _managedPolicy, value => _managedPolicy = value);
            _content.Add(new Button(() => ShowTab(HubTab.ToolsAndMcp)) { text = "Configure and Apply Tool Permissions" });
            var sample = new TextField("Untrusted Sample") { value = _securitySample, multiline = true };
            sample.RegisterValueChangedCallback(e => _securitySample = e.newValue); _content.Add(sample);
            _content.Add(new Button(() =>
            {
                _lastManagementResult = ToolkitDiagnosticRegistry.RedactSensitive(JsonConvert.SerializeObject(PromptInjectionGuard.ScanAndWrapUntrusted(_securitySample), Formatting.Indented));
                RebuildContent();
            }) { text = "Scan and Delimit Untrusted Input" });
            _content.Add(new Label("Trusted tool approval handler: " + (WorkflowRunner.ToolApprovalHandler == null ? "Not configured" : "Configured")));
            _content.Add(new Label("Trusted action approval handler: " + (WorkflowRunner.ActionApprovalHandler == null ? "Not configured" : "Configured")));
            ManagerResult();
        }

        private void RenderReusableProfilesManagerTab()
        {
            AddHeader("Reusable Configuration Profile Manager", "Create, edit, duplicate and save the actual reusable framework profiles. Profiles are Unity assets and contain credential variable names, never raw keys.");
            RenderProfileListSection<LlmProviderProfileAsset>("+ Provider / Model Profile");
            RenderProfileListSection<KnowledgeBaseProfileAsset>("+ Knowledge Profile");
            RenderProfileListSection<XraiAgentManagerProfileAsset>("+ Agent Profile");
            RenderProfileListSection<XraiToolPolicyProfileAsset>("+ Tool Policy Profile");
            RenderProfileListSection<XraiVisionManagerProfileAsset>("+ Vision Profile");
            RenderProfileListSection<XraiEvaluationManagerProfileAsset>("+ Evaluation Profile");
            RenderProfileListSection<MemoryProfileAsset>("+ Memory Profile");
            RenderProfileListSection<DeploymentProfileAsset>("+ Deployment Profile");
        }

        private void RenderServiceManagerTab()
        {
            AddHeader("AI Service Manager", "Use the existing service manager's persisted interpreter/service-kind/path/port configuration, actual hardware and service checks, owned process lifecycle and recovery controls.");
            _content.Add(new Button(XraiAiServiceManagerWindow.ShowWindow) { text = "Open Existing AI Service Manager" });
            _content.Add(new HelpBox("This opens the actual shared service manager. No process/model status is assumed until its live checks execute.", HelpBoxMessageType.Info));
        }

        private void RenderRuntimeMonitoring()
        {
            var tracker = WorkflowRunner.GlobalCostTracker;
            _content.Add(new Label("Runtime recorded tokens: " + (tracker?.GetTotalTokens() ?? 0)));
            _content.Add(new Label("Runtime estimated cost USD: " + (tracker?.GetTotalCostUsd() ?? 0)));
            foreach (var record in (tracker?.GetRecords() ?? Array.Empty<XRAI.Toolkit.Runtime.Providers.TokenUsageRecord>()).Reverse().Take(20))
                _content.Add(new Label(ToolkitDiagnosticRegistry.RedactSensitive(record.ProviderId + " | " + record.Model + " | tokens=" + record.TotalTokens +
                    " | total_ms=" + record.LatencyMs + " | load_ms=" + (record.ModelLoadDurationMs?.ToString("F1") ?? "n/a") +
                    " | prompt_ms=" + (record.PromptEvaluationDurationMs?.ToString("F1") ?? "n/a") +
                    " | generation_ms=" + (record.GenerationDurationMs?.ToString("F1") ?? "n/a"))));
            _content.Add(new Button(() => RebuildContent()) { text = "Refresh Actual Runtime Records" });
        }

        private void RenderCurrentTemplatesManagerTab()
        {
            AddHeader("Workflow & Template Manager", "Browse all registered application workflows, validate their actual graph, open/edit/save and execute in the existing Studio.");
            foreach (var template in ApplicationTemplateRegistry.GetAll())
            {
                var captured = template;
                _content.Add(new Label(template.DisplayName + " [" + template.TemplateId + "]"));
                var open = new Button(() =>
                {
                    try
                    {
                        var graph = ApplicationTemplateRegistry.Build(captured.TemplateId);
                        var validation = WorkflowNodeSchemaRegistry.ValidateGraph(graph);
                        if (!validation.IsValid) throw new InvalidOperationException("Template graph has " + validation.ErrorCount + " validation error(s).");
                        string temp = Path.Combine(Path.GetTempPath(), "xrai-manager-template-" + Guid.NewGuid().ToString("N") + ".json");
                        try { File.WriteAllText(temp, graph.ToJson()); XraiMainWorkspaceWindow.ShowWindow().LoadWorkflowFromPath(temp); }
                        finally { if (File.Exists(temp)) File.Delete(temp); }
                        SetStatus("Opened actual template; configure live providers before functional acceptance.");
                    }
                    catch (Exception exception) { SetStatus(ToolkitDiagnosticRegistry.RedactSensitive(exception.Message), true); }
                }) { text = "Validate and Open Workflow" };
                open.SetEnabled(template.IsAvailable); _content.Add(open);
            }
        }

        private void RenderConfiguredKnowledgeControls()
        {
            SelectManagedProfile("Execution Knowledge Profile", _managedKnowledge, value => _managedKnowledge = value);
            var source = new TextField("Source Document Path") { value = _managementDocumentPath };
            source.RegisterValueChangedCallback(e => _managementDocumentPath = e.newValue); _content.Add(source);
            ExecuteButton("Retrieve Using Selected Configuration", async token =>
            {
                var node = XraiAdvancedManagementOperations.CreateKnowledgeNode(_managedKnowledge, _managementDocumentPath);
                var result = await WorkflowRunner.ExecuteRagNodeAsync(node, _kbTestQuery, token);
                return JsonConvert.SerializeObject(result ?? new KnowledgeRetrievalResult { Supported = false, Status = KnowledgeRetrievalStatus.Failed }, Formatting.Indented);
            });
            ExecuteButton("Index Source into Selected External Collection", async token =>
            {
                var node = XraiAdvancedManagementOperations.CreateKnowledgeNode(_managedKnowledge, _managementDocumentPath);
                if (node.RetrievalMode != "external_rag" || string.IsNullOrWhiteSpace(node.VectorServiceUrl)) throw new ArgumentException("Configure an actual external vector service before indexing.");
                int chunks = await WorkflowRunner.IndexExternalRagDocumentAsync(node, token);
                return "Indexed " + chunks + " actual source chunks into collection " + node.KnowledgeBaseId + ".";
            });
            ManagerResult();
        }
    }
}
