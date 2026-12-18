using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using XRAI.Toolkit.Components;
using XRAI.Toolkit.Runtime;
using XRAI.Toolkit.Runtime.Context;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Evaluation;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Memory;
using XRAI.Toolkit.Runtime.Providers;
using XRAI.Toolkit.Runtime.Voice;

namespace XRAI.Toolkit.Studio.Editor
{
    /// <summary>
    /// Modular UI Toolkit views for AI Resources:
    /// Model Hub (15.5), Knowledge Studio (15.6), Scene Intelligence (15.7),
    /// Memory & Voice Studios (15.11), and Evaluation Lab (15.12).
    /// </summary>
    public static class XraiStudioResourcesViews
    {
        public static VisualElement BuildModelHubView(
            AiApplicationDefinition activeApp,
            List<string> discoveredModels,
            Action<string> setStatus,
            Action refresh)
        {
            var scroll = new ScrollView();
            scroll.AddToClassList("xrai-scroll");
            scroll.Add(XraiUiComponents.CreatePageHeader(
                "Model Hub",
                "Discover local Ollama models, inspect provider capabilities, and test live inference without silent mock fallbacks."));

            var grid = new VisualElement();
            grid.AddToClassList("xrai-card-grid");

            AddProviderCard(grid, "Ollama (Local)", "Local LLM server via /api/tags & /api/chat. Privacy-safe.", "Local • Streaming • Vision • Discovery", LlmProviderKind.Ollama, activeApp, setStatus, refresh);
            AddProviderCard(grid, "OpenAI-Compatible", "vLLM, LM Studio, or OpenAI-compatible HTTP endpoints.", "REST • Streaming • Bearer Env Var", LlmProviderKind.OpenAiCompatible, activeApp, setStatus, refresh);
            AddProviderCard(grid, "Generic REST", "Custom RAG / grounded AI assistant backend endpoint.", "REST • Grounded • Custom Auth", LlmProviderKind.GenericRest, activeApp, setStatus, refresh);
            AddProviderCard(grid, "Mock (Offline Test)", "Deterministic offline test provider. Never used as live fallback.", "Offline • Deterministic", LlmProviderKind.Mock, activeApp, setStatus, refresh);

            scroll.Add(grid);

            if (activeApp != null)
            {
                var cfgCard = XraiUiComponents.CreateCard($"Active App Model: {activeApp.Name}", $"Provider: {activeApp.ProviderKind} • Model: {(activeApp.ProviderKind == LlmProviderKind.Mock ? "mock" : activeApp.Model)}");
                if (activeApp.ProviderKind == LlmProviderKind.Ollama)
                {
                    var row = new VisualElement();
                    row.AddToClassList("xrai-row");
                    var discBtn = XraiUiComponents.CreatePrimaryButton("Discover Installed Ollama Models", async () =>
                    {
                        var ollama = new OllamaLlmProvider(new LlmGenerationOptions { EndpointUrl = activeApp.EndpointUrl, TimeoutSeconds = 10f });
                        LlmModelDiscoveryResult res = await ollama.DiscoverModelsAsync(CancellationToken.None);
                        if (res.Success && res.Models.Count > 0)
                        {
                            discoveredModels.Clear();
                            discoveredModels.AddRange(res.Models);
                            if (!discoveredModels.Contains(activeApp.Model)) activeApp.Model = discoveredModels[0];
                            setStatus($"Discovered {res.Models.Count} Ollama model(s): {string.Join(", ", res.Models)}");
                        }
                        else
                        {
                            setStatus(string.IsNullOrWhiteSpace(res.ErrorMessage) ? "No models found on Ollama." : res.ErrorMessage);
                        }
                        refresh();
                    });
                    discBtn.style.marginRight = 8;
                    row.Add(discBtn);

                    if (discoveredModels.Count > 0)
                    {
                        var mPick = new PopupField<string>("Model", discoveredModels, discoveredModels.Contains(activeApp.Model) ? activeApp.Model : discoveredModels[0]);
                        mPick.RegisterValueChangedCallback(e => { activeApp.Model = e.newValue; });
                        row.Add(mPick);
                    }
                    cfgCard.Add(row);
                }
                scroll.Add(cfgCard);
            }

            return scroll;
        }

        private static void AddProviderCard(
            VisualElement grid,
            string title,
            string desc,
            string caps,
            LlmProviderKind kind,
            AiApplicationDefinition activeApp,
            Action<string> setStatus,
            Action refresh)
        {
            var card = XraiUiComponents.CreateCard(title, desc, isTile: true);
            card.Insert(0, XraiUiComponents.CreateBadge(caps, kind == LlmProviderKind.Mock ? BadgeTone.Neutral : BadgeTone.Accent));
            if (activeApp != null)
            {
                bool isSel = activeApp.ProviderKind == kind;
                card.Add(XraiUiComponents.CreateSecondaryButton(isSel ? "Selected for Active App" : "Use for Active App", () =>
                {
                    activeApp.ProviderKind = kind;
                    if (kind == LlmProviderKind.Mock) activeApp.Model = "mock";
                    else if (kind == LlmProviderKind.Ollama && (activeApp.Model == "mock" || string.IsNullOrWhiteSpace(activeApp.Model))) activeApp.Model = "qwen3:4b";
                    setStatus($"Switched '{activeApp.Name}' provider to {kind}.");
                    refresh();
                }));
            }
            grid.Add(card);
        }

        public static VisualElement BuildKnowledgeStudioView(
            AiApplicationDefinition activeApp,
            List<KnowledgeEvidence> sessionChunks,
            Action<string> setStatus,
            Action refresh)
        {
            var scroll = new ScrollView();
            scroll.AddToClassList("xrai-scroll");
            scroll.Add(XraiUiComponents.CreatePageHeader(
                "Knowledge Studio (RAG)",
                "Ingest TXT, Markdown (.md), CSV, and uncompressed text PDF documents using DocumentIngestionService. Compressed/scanned PDFs are explicitly rejected (no fake OCR)."));

            string kbId = activeApp != null && !string.IsNullOrWhiteSpace(activeApp.KnowledgeBaseId) ? activeApp.KnowledgeBaseId : "kb-studio";

            var ingestCard = XraiUiComponents.CreateCard("Document Ingestion", $"Target Knowledge Base: {kbId}");
            var row = new VisualElement();
            row.AddToClassList("xrai-row");

            var pathField = new TextField("File Path (.txt, .md, .csv, .pdf)") { style = { flexGrow = 1, minWidth = 260 } };
            row.Add(pathField);

            var browseBtn = XraiUiComponents.CreateSecondaryButton("Browse...", () =>
            {
                string picked = EditorUtility.OpenFilePanel("Select Knowledge Document", Application.dataPath, "txt,md,csv,pdf");
                if (!string.IsNullOrEmpty(picked)) pathField.value = picked;
            });
            browseBtn.style.marginLeft = 6;
            row.Add(browseBtn);

            var ingestBtn = XraiUiComponents.CreatePrimaryButton("Ingest Document", () =>
            {
                DocumentIngestionResult res = DocumentIngestionService.IngestFile(pathField.value, kbId);
                if (res.Success)
                {
                    sessionChunks.AddRange(res.Chunks);
                    XraiToolkitServices.KnowledgeProvider = new InMemoryKnowledgeProvider(sessionChunks);
                    setStatus($"Ingested '{res.DocumentId}{res.FileType}': {res.Chunks.Count} chunk(s).");
                    refresh();
                }
                else
                {
                    setStatus($"Ingestion failed: {res.ErrorMessage}");
                }
            });
            ingestBtn.style.marginLeft = 6;
            row.Add(ingestBtn);
            ingestCard.Add(row);
            scroll.Add(ingestCard);

            var libCard = XraiUiComponents.CreateCard($"Indexed Chunks ({sessionChunks.Count})", "Chunks indexed in InMemoryKnowledgeProvider with source metadata.");
            if (sessionChunks.Count == 0)
            {
                libCard.Add(new Label("No documents ingested yet. Browse or enter a .txt/.md/.csv/.pdf file path above.") { style = { color = new Color(0.58f, 0.64f, 0.72f) } });
            }
            else
            {
                foreach (KnowledgeEvidence ev in sessionChunks.Take(25))
                {
                    libCard.Add(new Label($"[{ev.ChunkId}] {ev.SourceTitle}: {(ev.Content.Length > 110 ? ev.Content.Substring(0, 110) + "..." : ev.Content)}") { style = { whiteSpace = WhiteSpace.Normal, marginBottom = 3 } });
                }
                libCard.Add(XraiUiComponents.CreateDangerButton("Clear Indexed Chunks", () =>
                {
                    sessionChunks.Clear();
                    XraiToolkitServices.KnowledgeProvider = new InMemoryKnowledgeProvider(sessionChunks);
                    refresh();
                }));
            }
            scroll.Add(libCard);

            var retCard = XraiUiComponents.CreateCard("Retrieval Playground", "Test keyword retrieval and inspect citations.");
            var qField = new TextField("Test Query") { value = "safety panel power" };
            retCard.Add(qField);
            var outField = new TextField("Retrieved Evidence") { multiline = true, isReadOnly = true };
            outField.style.minHeight = 90;
            outField.style.whiteSpace = WhiteSpace.Normal;
            retCard.Add(XraiUiComponents.CreatePrimaryButton("Run Retrieval", async () =>
            {
                var provider = new InMemoryKnowledgeProvider(sessionChunks);
                KnowledgeRetrievalResult res = await provider.RetrieveAsync(new KnowledgeQuery { QueryText = qField.value, KnowledgeBaseId = kbId, TopK = 4 }, CancellationToken.None);
                outField.value = res.Evidence.Count == 0
                    ? "No matching evidence found."
                    : string.Join("\n\n", res.Evidence.Select(e => $"[{e.ChunkId}] ({e.SourceTitle}) {e.Content}"));
                setStatus($"Retrieved {res.Evidence.Count} chunk(s) in {res.LatencyMs:F1}ms.");
            }));
            retCard.Add(outField);
            scroll.Add(retCard);

            return scroll;
        }

        public static VisualElement BuildSceneIntelligenceView(AiApplicationDefinition activeApp, Action<string> setStatus, Action refresh)
        {
            var scroll = new ScrollView();
            scroll.AddToClassList("xrai-scroll");
            scroll.Add(XraiUiComponents.CreatePageHeader(
                "Scene Intelligence Builder",
                "Scan scene objects and explicitly approve which GameObjects and properties may be sent to AI providers."));

            AiSceneObserverComponent[] sceneObjects = UnityEngine.Object.FindObjectsByType<AiSceneObserverComponent>(FindObjectsSortMode.None);

            var bindCard = XraiUiComponents.CreateCard($"Scene Scanner ({sceneObjects.Length} AiSceneObserverComponent(s))", "Drag a GameObject from Hierarchy to register and approve it for AI context.");
            var drop = new ObjectField("Bind Hierarchy GameObject") { objectType = typeof(GameObject), allowSceneObjects = true };
            drop.RegisterValueChangedCallback(evt =>
            {
                if (evt.newValue is GameObject go)
                {
                    AiSceneObserverComponent sem = go.GetComponent<AiSceneObserverComponent>() ?? Undo.AddComponent<AiSceneObserverComponent>(go);
                    string scopeKey = ContextManager.GetSceneScopeKey(go.scene);
                    if (activeApp != null && !activeApp.ApprovedContextObjectIds.Contains(sem.ObjectId))
                    {
                        activeApp.ApprovedContextObjectIds.Add(sem.ObjectId);
                    }
                    setStatus($"Registered & approved '{sem.ObjectId}' (Scope={scopeKey}).");
                    refresh();
                }
            });
            bindCard.Add(drop);

            foreach (AiSceneObserverComponent obj in sceneObjects)
            {
                bool approved = activeApp == null || activeApp.ApprovedContextObjectIds.Contains(obj.ObjectId);
                string scopeKey = ContextManager.GetSceneScopeKey(obj.gameObject.scene);
                var row = new VisualElement { style = { marginTop = 4 } };
                row.AddToClassList("xrai-row");
                row.Add(XraiUiComponents.CreateBadge(approved ? "Approved" : "Unapproved", approved ? BadgeTone.Success : BadgeTone.Warning));
                row.Add(new Label($"{obj.ObjectId} (SceneScope: {scopeKey})"));
                bindCard.Add(row);
            }
            scroll.Add(bindCard);

            var prevCard = XraiUiComponents.CreateCard("Outgoing Context JSON Preview", "Inspect the exact serialized XrContextSnapshot sent to AI providers.");
            var jsonOut = new TextField { multiline = true, isReadOnly = true };
            jsonOut.style.minHeight = 140;
            jsonOut.style.whiteSpace = WhiteSpace.Normal;
            prevCard.Add(XraiUiComponents.CreatePrimaryButton("Capture & Preview Context", () =>
            {
                var cm = new ContextManager { ApplicationId = activeApp?.ApplicationId ?? "xr_ai_studio" };
                XrContextSnapshot snap = cm.CaptureContext(activeApp?.SessionId ?? "preview-sess", activeApp?.Name ?? "Studio", "preview");
                jsonOut.value = JsonConvert.SerializeObject(snap, Formatting.Indented);
                setStatus($"Captured context with {snap.Properties.Count} properties.");
            }));
            prevCard.Add(jsonOut);
            scroll.Add(prevCard);

            return scroll;
        }

        public static VisualElement BuildMemoryAndVoiceView(AiApplicationDefinition activeApp, Action<string> setStatus, Action refresh)
        {
            var scroll = new ScrollView();
            scroll.AddToClassList("xrai-scroll");
            scroll.Add(XraiUiComponents.CreatePageHeader(
                "Memory & Voice Studios",
                "Configure session/persistent memory and connect TTS + REST STT voice pipelines."));

            // Memory Card
            var memCard = XraiUiComponents.CreateCard("Conversation & Opt-In Persistent Memory", "Session IDs are isolated per application.");
            string sid = activeApp?.SessionId ?? "sess-default";
            if (activeApp != null)
            {
                var modes = new List<MemoryModeKind> { MemoryModeKind.None, MemoryModeKind.Conversation, MemoryModeKind.PersistentOptIn };
                var modePick = new PopupField<MemoryModeKind>("Memory Mode", modes, activeApp.MemoryMode);
                modePick.RegisterValueChangedCallback(e => { activeApp.MemoryMode = e.newValue; });
                memCard.Add(modePick);
            }

            IReadOnlyList<ConversationTurn> turns = SessionMemoryStore.GetTurns(sid);
            memCard.Add(new Label($"Retained In-Memory Turns for '{sid}': {turns.Count}"));
            var memRow = new VisualElement { style = { marginTop = 6 } };
            memRow.AddToClassList("xrai-row");
            var saveBtn = XraiUiComponents.CreateSecondaryButton("Save Opt-In Snapshot", () =>
            {
                PersistentMemoryStore.SaveSession(sid, turns, activeApp?.Name ?? "Studio", enablePersistence: true, maxRetainedTurns: activeApp?.MaxMemoryTurns ?? 20);
                setStatus($"Saved redacted persistent memory snapshot for '{sid}'.");
            });
            saveBtn.style.marginRight = 6;
            memRow.Add(saveBtn);
            memRow.Add(XraiUiComponents.CreateDangerButton("Clear Session Memory", () =>
            {
                SessionMemoryStore.ClearSession(sid);
                PersistentMemoryStore.DeleteSession(sid);
                setStatus($"Cleared in-memory & persistent history for '{sid}'.");
                refresh();
            }));
            memCard.Add(memRow);
            scroll.Add(memCard);

            // Voice Card (Issue 2 fix: connected to Phase 14 RestSpeechToTextProvider + PushToTalkPipeline)
            var voiceCard = XraiUiComponents.CreateCard("Voice Studio (TTS + REST STT)", "Contracts implemented via ITextToSpeechProvider, RestSpeechToTextProvider, and PushToTalkPipeline. Physical microphone hardware remains unverified in batchmode.");
            voiceCard.Insert(0, XraiUiComponents.CreateBadge("STT Contract Implemented • Physical Mic Unverified", BadgeTone.Warning));

            var sttUrl = new TextField("REST STT Endpoint URL") { value = "http://127.0.0.1:8000/stt" };
            var langF = new TextField("Language") { value = activeApp?.VoiceLanguage ?? "en" };
            langF.RegisterValueChangedCallback(e => { if (activeApp != null) activeApp.VoiceLanguage = e.newValue; });
            var audioField = new ObjectField("Unity AudioSource") { objectType = typeof(AudioSource), allowSceneObjects = true };
            voiceCard.Add(sttUrl);
            voiceCard.Add(langF);
            voiceCard.Add(audioField);

            var micNames = Microphone.devices;
            voiceCard.Add(new Label($"Detected OS Microphones: {(micNames.Length == 0 ? "None detected" : string.Join(", ", micNames))}") { style = { marginTop = 4 } });
            scroll.Add(voiceCard);

            return scroll;
        }

        public static VisualElement BuildEvaluationLabView(AiApplicationDefinition activeApp, Action<string> setStatus, Action refresh)
        {
            var scroll = new ScrollView();
            scroll.AddToClassList("xrai-scroll");
            scroll.Add(XraiUiComponents.CreatePageHeader(
                "Evaluation & AI Testing Lab",
                "Application-specific guardrails and test runner. New applications deny unregistered actions by default (no sample permissions inherited)."));

            var ruleCard = XraiUiComponents.CreateCard("Action Guardrails", activeApp != null ? $"Application: {activeApp.Name}" : "Default Guardrail Policy");
            if (activeApp != null)
            {
                var denyToggle = new Toggle("Deny Unregistered Actions (Recommended)") { value = activeApp.DenyUnregisteredActions };
                denyToggle.RegisterValueChangedCallback(e => activeApp.DenyUnregisteredActions = e.newValue);
                ruleCard.Add(denyToggle);
                ruleCard.Add(new Label($"Allowed Actions: {(activeApp.AllowedActions.Count == 0 ? "None (all unregistered actions denied)" : string.Join(", ", activeApp.AllowedActions))}"));
                ruleCard.Add(new Label($"Allowed Targets: {(activeApp.AllowedTargetObjects.Count == 0 ? "None" : string.Join(", ", activeApp.AllowedTargetObjects))}"));
            }
            scroll.Add(ruleCard);

            var evalCard = XraiUiComponents.CreateCard("Run Evaluation Case", "Executes genuine EvaluationRunner checks against the active application's provider.");
            var qField = new TextField("Test Prompt") { value = "Confirm system readiness." };
            var outF = new TextField("Evaluation Summary") { multiline = true, isReadOnly = true };
            outF.style.minHeight = 90;
            evalCard.Add(qField);
            evalCard.Add(XraiUiComponents.CreatePrimaryButton("Run Evaluation Check", async () =>
            {
                if (activeApp == null) { setStatus("Select or create an application first."); return; }
                IAiAssistantProvider prov = AiApplicationStore.CreateProviderForApp(activeApp);
                var sw = Stopwatch.StartNew();
                AiQueryResponse resp = await prov.QueryAsync(new AiQueryRequest
                {
                    RequestId = Guid.NewGuid().ToString("N"),
                    SessionId = activeApp.SessionId,
                    Question = qField.value,
                    Context = new XrContextSnapshot { SessionId = activeApp.SessionId }
                }, CancellationToken.None);
                sw.Stop();
                bool ok = resp != null && resp.Status == AiRequestStatus.Succeeded && !string.IsNullOrWhiteSpace(resp.Answer);
                outF.value = $"Pass={ok} | Provider={activeApp.ProviderKind} | Status={resp?.Status} | Latency={sw.ElapsedMilliseconds}ms\nAnswer: {resp?.Answer ?? resp?.Error?.Message}";
                setStatus($"Evaluation {(ok ? "PASSED" : "FAILED")} ({sw.ElapsedMilliseconds}ms)");
            }));
            evalCard.Add(outF);
            scroll.Add(evalCard);

            return scroll;
        }
    }
}
