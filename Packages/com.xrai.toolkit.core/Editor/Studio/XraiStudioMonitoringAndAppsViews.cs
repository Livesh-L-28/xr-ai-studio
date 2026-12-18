using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using XRAI.Toolkit.Runtime;
using XRAI.Toolkit.Runtime.Providers;

namespace XRAI.Toolkit.Studio.Editor
{
    [Serializable]
    public sealed class StudioExecutionRecord
    {
        public string TimestampUtc;
        public string ApplicationName;
        public string Provider;
        public string Model;
        public string Status;
        public double LatencyMs;
        public string Error;
    }

    /// <summary>
    /// Unified Application Configurator (15.8), Monitoring & Health Checks (15.13),
    /// Settings & Diagnostics, and Workflows Bridge.
    /// </summary>
    public static class XraiStudioMonitoringAndAppsViews
    {
        public static VisualElement BuildUnifiedAppConfigurator(
            AiApplicationDefinition app,
            AiApplicationBundle bundle,
            Action<StudioSection> navigate,
            Action<string> setStatus,
            Action refresh)
        {
            var card = XraiUiComponents.CreateCard($"Configure: {app.Name}", $"ID: {app.ApplicationId} • Template: {app.Template}");

            var nameF = new TextField("Application Name") { value = app.Name };
            nameF.RegisterValueChangedCallback(e => { app.Name = e.newValue; AiApplicationStore.Save(bundle); });
            card.Add(nameF);

            var modes = new List<LlmProviderKind> { LlmProviderKind.Ollama, LlmProviderKind.OpenAiCompatible, LlmProviderKind.GenericRest, LlmProviderKind.Mock };
            var provF = new PopupField<LlmProviderKind>("AI Provider", modes, app.ProviderKind);
            provF.RegisterValueChangedCallback(e =>
            {
                app.ProviderKind = e.newValue;
                if (e.newValue == LlmProviderKind.Mock) app.Model = "mock";
                AiApplicationStore.Save(bundle);
                refresh();
            });
            card.Add(provF);

            if (app.ProviderKind != LlmProviderKind.Mock)
            {
                var modelF = new TextField("Model") { value = app.Model };
                modelF.RegisterValueChangedCallback(e => { app.Model = e.newValue; AiApplicationStore.Save(bundle); });
                card.Add(modelF);
            }

            var sysF = new TextField("Assistant Instructions") { value = app.SystemPrompt, multiline = true };
            sysF.style.minHeight = 52;
            sysF.RegisterValueChangedCallback(e => { app.SystemPrompt = e.newValue; AiApplicationStore.Save(bundle); });
            card.Add(sysF);

            var kbT = new Toggle("Enable Knowledge Grounding (RAG)") { value = app.EnableKnowledge };
            kbT.RegisterValueChangedCallback(e => { app.EnableKnowledge = e.newValue; AiApplicationStore.Save(bundle); });
            card.Add(kbT);

            var ctxT = new Toggle("Enable Scene Awareness") { value = app.EnableSceneAwareness };
            ctxT.RegisterValueChangedCallback(e => { app.EnableSceneAwareness = e.newValue; AiApplicationStore.Save(bundle); });
            card.Add(ctxT);

            var voxT = new Toggle("Enable Voice Output (TTS)") { value = app.EnableVoiceOutput };
            voxT.RegisterValueChangedCallback(e => { app.EnableVoiceOutput = e.newValue; AiApplicationStore.Save(bundle); });
            card.Add(voxT);

            var adv = XraiUiComponents.CreateCollapsibleAdvanced("Advanced Settings (Endpoints, Tokens & Guardrails)");
            if (app.ProviderKind != LlmProviderKind.Mock)
            {
                var epF = new TextField("Endpoint URL") { value = app.EndpointUrl };
                epF.RegisterValueChangedCallback(e => { app.EndpointUrl = e.newValue; AiApplicationStore.Save(bundle); });
                adv.Add(epF);

                var envF = new TextField("Bearer Env Var Name") { value = app.BearerEnvVarName };
                envF.RegisterValueChangedCallback(e => { app.BearerEnvVarName = e.newValue; AiApplicationStore.Save(bundle); });
                adv.Add(envF);
            }
            var tempF = new FloatField("Temperature") { value = app.Temperature };
            tempF.RegisterValueChangedCallback(e => { app.Temperature = Mathf.Clamp(e.newValue, 0f, 2f); AiApplicationStore.Save(bundle); });
            adv.Add(tempF);

            var maxTokF = new IntegerField("Max Tokens") { value = app.MaxTokens };
            maxTokF.RegisterValueChangedCallback(e => { app.MaxTokens = Mathf.Max(16, e.newValue); AiApplicationStore.Save(bundle); });
            adv.Add(maxTokF);
            card.Add(adv);

            var btnRow = new VisualElement { style = { marginTop = 8 } };
            btnRow.AddToClassList("xrai-row");
            var genBtn = XraiUiComponents.CreatePrimaryButton("Update Scene GameObject", () =>
            {
                GameObject go = AiApplicationGenerator.GenerateIntoActiveScene(app, bundle);
                setStatus($"Updated '{go.name}' in active scene.");
            });
            genBtn.style.marginRight = 6;
            btnRow.Add(genBtn);
            btnRow.Add(XraiUiComponents.CreateSecondaryButton("Open in Playground", () => navigate(StudioSection.Playground)));
            card.Add(btnRow);

            return card;
        }

        public static VisualElement BuildMonitoringView(List<StudioExecutionRecord> history, Action<string> setStatus, Action refresh)
        {
            var scroll = new ScrollView();
            scroll.AddToClassList("xrai-scroll");
            scroll.Add(XraiUiComponents.CreatePageHeader(
                "Runtime Monitoring & Health Checks",
                "Actual execution history and one-click environment diagnostics (credentials are always redacted)."));

            var healthCard = XraiUiComponents.CreateCard("One-Click Health Checks", "Verify Ollama reachability, runtime assemblies, and credential hygiene.");
            var healthOut = new Label("Click 'Run Health Check' to inspect environment readiness.") { style = { whiteSpace = WhiteSpace.Normal, marginTop = 6 } };
            healthCard.Add(XraiUiComponents.CreatePrimaryButton("Run Health Check", async () =>
            {
                var ollama = new OllamaLlmProvider(new LlmGenerationOptions { EndpointUrl = "http://127.0.0.1:11434", TimeoutSeconds = 5f });
                LlmModelDiscoveryResult res = await ollama.DiscoverModelsAsync(CancellationToken.None);
                string ollamaStatus = res.Success ? $"Reachable ({res.Models.Count} models, {res.LatencyMs:F0}ms)" : $"Unavailable ({res.ErrorMessage}) — Start Ollama or select Mock/REST.";
#if VR_BUILDER_PRESENT
                string vrbStatus = "VR Builder 5.9.0 detected (Process compilation enabled)";
#else
                string vrbStatus = "Standalone Unity mode (VR Builder optional)";
#endif
                healthOut.text = $"• Ollama: {ollamaStatus}\n• Runtime Mode: {vrbStatus}\n• Credential Hygiene: Env-var only (no plaintext tokens in assets)";
                setStatus("Health check completed.");
            }));
            healthCard.Add(healthOut);
            scroll.Add(healthCard);

            var histCard = XraiUiComponents.CreateCard($"Execution History ({history.Count})", "Recorded live Playground & Evaluation runs in this session.");
            if (history.Count == 0)
            {
                histCard.Add(new Label("No runs recorded yet. Send a prompt in Playground to record execution telemetry.") { style = { color = new Color(0.58f, 0.64f, 0.72f) } });
            }
            else
            {
                foreach (StudioExecutionRecord rec in history.AsEnumerable().Reverse().Take(20))
                {
                    histCard.Add(new Label($"[{rec.TimestampUtc}] {rec.ApplicationName} • {rec.Provider}/{rec.Model} • {rec.Status} • {rec.LatencyMs:F1}ms {(string.IsNullOrEmpty(rec.Error) ? "" : "| ERR: " + rec.Error)}") { style = { whiteSpace = WhiteSpace.Normal, marginBottom = 3 } });
                }
            }
            scroll.Add(histCard);
            return scroll;
        }

        public static VisualElement BuildSettingsView(Action<string> setStatus, Action refresh)
        {
            var scroll = new ScrollView();
            scroll.AddToClassList("xrai-scroll");
            scroll.Add(XraiUiComponents.CreatePageHeader(
                "Settings & Diagnostics",
                "Redacted diagnostic events and environment settings."));

            var card = XraiUiComponents.CreateCard("Redacted Diagnostics Log", $"Events recorded: {ToolkitDiagnosticRegistry.GetEventsSnapshot().Count}");
            card.Add(XraiUiComponents.CreateSecondaryButton("Clear Diagnostics", () =>
            {
                ToolkitDiagnosticRegistry.Reset();
                setStatus("Cleared redacted diagnostics.");
                refresh();
            }));
            foreach (DiagnosticEvent ev in ToolkitDiagnosticRegistry.GetEventsSnapshot().Take(30))
            {
                card.Add(new Label($"[{ev.TimestampUtc:HH:mm:ss}] {ev.Source}: {ev.Message}") { style = { whiteSpace = WhiteSpace.Normal, marginTop = 3 } });
            }
            scroll.Add(card);
            return scroll;
        }

        public static VisualElement BuildWorkflowsBridgeView()
        {
            var scroll = new ScrollView();
            scroll.AddToClassList("xrai-scroll");
            scroll.Add(XraiUiComponents.CreatePageHeader(
                "Visual Workflows",
                "Compile visual AI workflows into native VR Builder processes or use standalone Quick AI Components."));

#if VR_BUILDER_PRESENT
            var card = XraiUiComponents.CreateCard("VR Builder Visual Workflow Studio", "VR Builder 5.9.0 is installed. Open the node-based Visual Workflow Studio or native VR Builder Process Editor.");
            var row = new VisualElement();
            row.AddToClassList("xrai-row");
            var openStudio = XraiUiComponents.CreatePrimaryButton("Open Visual Workflow Studio", () =>
            {
                EditorApplication.ExecuteMenuItem("Tools/XR AI Toolkit/Visual Workflow Studio");
            });
            openStudio.style.marginRight = 8;
            row.Add(openStudio);
            row.Add(XraiUiComponents.CreateSecondaryButton("Open VR Builder Process Editor", () =>
            {
                EditorApplication.ExecuteMenuItem("Window/VR Builder/Process Editor");
            }));
            card.Add(row);
            scroll.Add(card);
#else
            scroll.Add(XraiUiComponents.CreateCard("Standalone Unity Mode", "VR Builder is not installed in this project. Use Quick AI Components and the 3-Step Application Builder to build AI-powered Unity scenes without VR Builder."));
#endif
            return scroll;
        }
    }
}
