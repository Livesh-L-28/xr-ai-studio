using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using XRAI.Toolkit.Runtime;
using XRAI.Toolkit.Runtime.Context;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Evaluation;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Memory;
using XRAI.Toolkit.Runtime.Providers;
using XRAI.Toolkit.Runtime.Session;
using XRAI.Toolkit.VRBuilder;
using XRAI.Toolkit.VRBuilder.Editor.Profiles;
using XRAI.Toolkit.VRBuilder.Editor.Services;

namespace XRAI.Toolkit.VRBuilder.Editor.VisualStudio
{
    /// <summary>
    /// Modular UI Toolkit views for the 10-section Unified Workspace inside VisualWorkflowStudioWindow.
    /// </summary>
    public static class WorkspaceSectionsView
    {
        public static VisualElement BuildAiModelsSection(ToolkitProfileBundle bundle, WorkflowGraph activeGraph, Action refresh, Action<string> setStatus)
        {
            var scroll = new ScrollView { style = { flexGrow = 1, paddingLeft = 18, paddingRight = 18, paddingTop = 14 } };
            scroll.Add(new Label("AI Models & Provider Profiles") { style = { fontSize = 18, unityFontStyleAndWeight = FontStyle.Bold, marginBottom = 8 } });
            scroll.Add(new HelpBox("Configure reusable LLM profiles once and reference them across workflows. Credentials use environment variable names only.", HelpBoxMessageType.Info));

            scroll.Add(new Button(() =>
            {
                bundle.LlmProfiles.Add(new LlmProfile { Name = $"New LLM Profile {bundle.LlmProfiles.Count + 1}" });
                ToolkitProfileStore.Save(bundle);
                refresh();
            }) { text = "+ New LLM Profile", style = { width = 160, marginBottom = 8 } });

            foreach (LlmProfile p in bundle.LlmProfiles.ToList())
            {
                var card = new VisualElement { style = { backgroundColor = new Color(0.22f, 0.22f, 0.24f), paddingLeft = 10, paddingRight = 10, paddingTop = 8, paddingBottom = 8, marginBottom = 8 } };
                var nameF = new TextField("Name") { value = p.Name };
                nameF.RegisterValueChangedCallback(e => { p.Name = e.newValue; ToolkitProfileStore.Save(bundle); });
                card.Add(nameF);

                var modes = new List<string> { "mock", "rest", "ollama", "openai_compatible" };
                var modeF = new PopupField<string>("Provider", modes, modes.Contains(p.ProviderMode) ? p.ProviderMode : "mock");
                modeF.RegisterValueChangedCallback(e => { p.ProviderMode = e.newValue; ToolkitProfileStore.Save(bundle); refresh(); });
                card.Add(modeF);

                if (p.ProviderMode != "mock")
                {
                    var epF = new TextField("Endpoint URL") { value = p.EndpointUrl };
                    epF.RegisterValueChangedCallback(e => { p.EndpointUrl = e.newValue; ToolkitProfileStore.Save(bundle); });
                    card.Add(epF);
                }
                if (p.ProviderMode == "ollama" || p.ProviderMode == "openai_compatible")
                {
                    var mF = new TextField("Model") { value = p.Model };
                    mF.RegisterValueChangedCallback(e => { p.Model = e.newValue; ToolkitProfileStore.Save(bundle); });
                    card.Add(mF);
                }
                if (p.ProviderMode == "rest" || p.ProviderMode == "openai_compatible")
                {
                    var envF = new TextField("Bearer Env Var") { value = p.BearerEnvVarName };
                    envF.RegisterValueChangedCallback(e => { p.BearerEnvVarName = e.newValue; ToolkitProfileStore.Save(bundle); });
                    card.Add(envF);
                }

                var row = new VisualElement { style = { flexDirection = FlexDirection.Row, marginTop = 4 } };
                row.Add(new Button(() =>
                {
                    ToolkitProfileStore.DuplicateLlmProfile(bundle, p);
                    ToolkitProfileStore.Save(bundle);
                    refresh();
                }) { text = "Duplicate" });
                row.Add(new Button(() =>
                {
                    if (!ToolkitProfileStore.TryDeleteLlmProfile(bundle, p.ProfileId, activeGraph, out string err))
                    {
                        setStatus(err);
                    }
                    else
                    {
                        ToolkitProfileStore.Save(bundle);
                        setStatus($"Deleted profile '{p.Name}'.");
                        refresh();
                    }
                }) { text = "Delete" });
                card.Add(row);
                scroll.Add(card);
            }
            return scroll;
        }

        public static VisualElement BuildKnowledgeBasesSection(ToolkitProfileBundle bundle, Action refresh, Action<string> setStatus)
        {
            var scroll = new ScrollView { style = { flexGrow = 1, paddingLeft = 18, paddingRight = 18, paddingTop = 14 } };
            scroll.Add(new Label("Knowledge Bases (RAG)") { style = { fontSize = 18, unityFontStyleAndWeight = FontStyle.Bold, marginBottom = 8 } });
            scroll.Add(new HelpBox("Supports In-Memory Knowledge Bases (with plain-text chunking) and External/Combined Retrieval Services. Fake PDF indexing is not simulated.", HelpBoxMessageType.Info));

            KnowledgeProfile kp = bundle.KnowledgeProfiles[0];
            var kbIdF = new TextField("Knowledge Base ID") { value = kp.KnowledgeBaseId };
            kbIdF.RegisterValueChangedCallback(e => { kp.KnowledgeBaseId = e.newValue; ToolkitProfileStore.Save(bundle); });
            scroll.Add(kbIdF);

            var docTitleF = new TextField("New Document Title") { value = "Equipment Safety Note" };
            var docBodyF = new TextField("Plain-Text Content to Chunk") { value = "Always close the access panel before toggling main power.", multiline = true };
            scroll.Add(docTitleF);
            scroll.Add(docBodyF);

            var row = new VisualElement { style = { flexDirection = FlexDirection.Row, marginTop = 6 } };
            row.Add(new Button(() =>
            {
                List<KnowledgeEntryDto> chunks = ToolkitProfileStore.ChunkPlainText($"doc-{kp.ManualEntries.Count + 1}", docTitleF.value, docBodyF.value);
                kp.ManualEntries.AddRange(chunks);
                ToolkitProfileStore.Save(bundle);
                AiToolkitRuntimeRegistry.KnowledgeProvider = ToolkitProfileStore.BuildKnowledgeProvider(kp);
                setStatus($"Added {chunks.Count} chunk(s) to '{kp.KnowledgeBaseId}'.");
                refresh();
            }) { text = "Chunk & Add Text Entry" });
            row.Add(new Button(() =>
            {
                AiToolkitRuntimeRegistry.KnowledgeProvider = ToolkitProfileStore.BuildKnowledgeProvider(kp);
                setStatus($"Activated InMemoryKnowledgeProvider with {kp.ManualEntries.Count} chunks.");
            }) { text = "Activate Knowledge Provider" });
            scroll.Add(row);

            scroll.Add(new Label($"Stored Chunks ({kp.ManualEntries.Count})") { style = { unityFontStyleAndWeight = FontStyle.Bold, marginTop = 10 } });
            foreach (KnowledgeEntryDto entry in kp.ManualEntries.ToList())
            {
                var r = new VisualElement { style = { flexDirection = FlexDirection.Row, marginBottom = 2 } };
                r.Add(new Label($"[{entry.ChunkId}] {entry.SourceTitle}: {entry.Content}") { style = { flexGrow = 1, whiteSpace = WhiteSpace.Normal } });
                r.Add(new Button(() =>
                {
                    kp.ManualEntries.Remove(entry);
                    ToolkitProfileStore.Save(bundle);
                    refresh();
                }) { text = "Remove", style = { width = 70 } });
                scroll.Add(r);
            }
            return scroll;
        }

        public static VisualElement BuildSceneContextSection(ToolkitProfileBundle bundle, Action<string> setStatus)
        {
            var scroll = new ScrollView { style = { flexGrow = 1, paddingLeft = 18, paddingRight = 18, paddingTop = 14 } };
            scroll.Add(new Label("Scene Context Builder") { style = { fontSize = 18, unityFontStyleAndWeight = FontStyle.Bold, marginBottom = 8 } });
            SemanticSceneObject[] objs = UnityEngine.Object.FindObjectsByType<SemanticSceneObject>(FindObjectsSortMode.None);
            scroll.Add(new Label($"SemanticSceneObjects in Active Scene: {objs.Length}"));

            var drop = new ObjectField("Bind Hierarchy GameObject") { objectType = typeof(GameObject), allowSceneObjects = true };
            drop.RegisterValueChangedCallback(evt =>
            {
                if (evt.newValue is GameObject go)
                {
                    SemanticSceneObject sem = go.GetComponent<SemanticSceneObject>() ?? go.AddComponent<SemanticSceneObject>();
                    if (!bundle.ContextProfiles[0].BoundObjectIds.Contains(sem.SemanticId))
                    {
                        bundle.ContextProfiles[0].BoundObjectIds.Add(sem.SemanticId);
                        ToolkitProfileStore.Save(bundle);
                    }
                    setStatus($"Bound '{sem.SemanticId}' (Scope={sem.ResolvedScopeKey}).");
                }
            });
            scroll.Add(drop);

            foreach (SemanticSceneObject o in objs)
            {
                scroll.Add(new Label($"- {o.SemanticId} (Scope={o.ResolvedScopeKey})"));
            }

            var previewOut = new TextField("Serialized Context Preview") { multiline = true, isReadOnly = true, value = string.Empty };
            previewOut.style.whiteSpace = WhiteSpace.Normal;
            scroll.Add(new Button(() =>
            {
                var cm = new ContextManager { ApplicationId = bundle.ContextProfiles[0].ApplicationId };
                XrContextSnapshot snap = cm.CaptureContext("preview-session", "preview-proc", "preview-step");
                previewOut.value = Newtonsoft.Json.JsonConvert.SerializeObject(snap, Newtonsoft.Json.Formatting.Indented);
            }) { text = "Preview Outgoing Context JSON", style = { width = 220, marginTop = 8 } });
            scroll.Add(previewOut);
            return scroll;
        }

        public static VisualElement BuildMemorySection(ToolkitProfileBundle bundle, Action<string> setStatus)
        {
            var scroll = new ScrollView { style = { flexGrow = 1, paddingLeft = 18, paddingRight = 18, paddingTop = 14 } };
            scroll.Add(new Label("Session Memory") { style = { fontSize = 18, unityFontStyleAndWeight = FontStyle.Bold, marginBottom = 8 } });
            MemoryProfile mp = bundle.MemoryProfiles[0];

            var en = new Toggle("Enable Session Memory") { value = mp.Enabled };
            en.RegisterValueChangedCallback(e => { mp.Enabled = e.newValue; ToolkitProfileStore.Save(bundle); });
            scroll.Add(en);

            var turns = new IntegerField("Max History Turns") { value = mp.MaxHistoryTurns };
            turns.RegisterValueChangedCallback(e => { mp.MaxHistoryTurns = Mathf.Max(1, e.newValue); ToolkitProfileStore.Save(bundle); });
            scroll.Add(turns);

            var sidF = new TextField("Inspect / Reset Session ID") { value = "sess-multiturn" };
            scroll.Add(sidF);
            var preview = new TextField("Retained Turns") { multiline = true, isReadOnly = true };
            var row = new VisualElement { style = { flexDirection = FlexDirection.Row, marginTop = 6 } };
            row.Add(new Button(() =>
            {
                IReadOnlyList<ConversationTurn> list = SessionMemoryStore.GetTurns(sidF.value);
                preview.value = list.Count == 0 ? "No turns retained." : string.Join("\n", list.Select(t => $"[{t.Role}] {t.Content}"));
            }) { text = "Refresh Turns" });
            row.Add(new Button(() =>
            {
                SessionMemoryStore.ClearSession(sidF.value);
                ContextManager.ResetSession(sidF.value);
                preview.value = "Cleared.";
                setStatus($"Cleared memory for '{sidF.value}'.");
            }) { text = "Reset Session Memory" });
            scroll.Add(row);
            scroll.Add(preview);
            return scroll;
        }

        public static VisualElement BuildEvaluationSection(ToolkitProfileBundle bundle, Action<string> setStatus)
        {
            var scroll = new ScrollView { style = { flexGrow = 1, paddingLeft = 18, paddingRight = 18, paddingTop = 14 } };
            scroll.Add(new Label("Evaluation & Guardrails") { style = { fontSize = 18, unityFontStyleAndWeight = FontStyle.Bold, marginBottom = 8 } });
            EvaluationProfile ep = bundle.EvaluationProfiles[0];
            scroll.Add(new Label($"Active Profile: {ep.ProfileId} (Domain={ep.Domain})"));
            scroll.Add(new Label($"Allowed Actions: {string.Join(", ", ep.AllowedActions)}"));
            scroll.Add(new Label($"Allowed Targets: {string.Join(", ", ep.AllowedTargetObjects)}"));

            scroll.Add(new Button(() =>
            {
                AiToolkitRuntimeRegistry.ActiveEvaluationProfile = ep;
                setStatus($"Activated EvaluationProfile '{ep.ProfileId}'.");
            }) { text = "Activate Evaluation Profile", style = { width = 200, marginTop = 6 } });
            return scroll;
        }

        public static VisualElement BuildVoiceSection(ToolkitProfileBundle bundle, Action<string> setStatus)
        {
            var scroll = new ScrollView { style = { flexGrow = 1, paddingLeft = 18, paddingRight = 18, paddingTop = 14 } };
            scroll.Add(new Label("Voice Output Configuration") { style = { fontSize = 18, unityFontStyleAndWeight = FontStyle.Bold, marginBottom = 8 } });
            scroll.Add(new HelpBox("TTS Output (ITextToSpeechProvider + Unity AudioSource) and REST STT contracts (RestSpeechToTextProvider + PushToTalkPipeline) are implemented. Physical microphone hardware capture requires manual testing.", HelpBoxMessageType.Info));

            VoiceProfile vp = bundle.VoiceProfiles[0];
            var langF = new TextField("Language") { value = vp.Language };
            langF.RegisterValueChangedCallback(e => { vp.Language = e.newValue; ToolkitProfileStore.Save(bundle); });
            scroll.Add(langF);

            var voiceF = new TextField("Voice ID") { value = vp.VoiceId };
            voiceF.RegisterValueChangedCallback(e => { vp.VoiceId = e.newValue; ToolkitProfileStore.Save(bundle); });
            scroll.Add(voiceF);

            var audioF = new ObjectField("AudioSource") { objectType = typeof(AudioSource), allowSceneObjects = true };
            audioF.RegisterValueChangedCallback(e =>
            {
                if (e.newValue is AudioSource src)
                {
                    vp.AudioSourceObjectName = src.gameObject.name;
                    ToolkitProfileStore.Save(bundle);
                    setStatus($"Bound AudioSource '{vp.AudioSourceObjectName}'.");
                }
            });
            scroll.Add(audioF);
            return scroll;
        }

        public static VisualElement BuildPlaygroundSection(ToolkitProfileBundle bundle, Action<string> setStatus)
        {
            var scroll = new ScrollView { style = { flexGrow = 1, paddingLeft = 18, paddingRight = 18, paddingTop = 14 } };
            scroll.Add(new Label("AI & RAG Playground") { style = { fontSize = 18, unityFontStyleAndWeight = FontStyle.Bold, marginBottom = 8 } });

            List<string> profileNames = bundle.LlmProfiles.Select(p => p.Name).ToList();
            int selIdx = 0;
            var profPick = new PopupField<string>("LLM Profile", profileNames, profileNames[0]);
            profPick.RegisterValueChangedCallback(e => selIdx = profileNames.IndexOf(e.newValue));
            scroll.Add(profPick);

            var promptF = new TextField("Prompt") { value = "Confirm XR AI Toolkit readiness in one short sentence.", multiline = true };
            scroll.Add(promptF);
            var outF = new TextField("Response Output") { multiline = true, isReadOnly = true };
            outF.style.whiteSpace = WhiteSpace.Normal;

            scroll.Add(new Button(async () =>
            {
                LlmProfile lp = bundle.LlmProfiles[Mathf.Clamp(selIdx, 0, bundle.LlmProfiles.Count - 1)];
                var opts = new LlmGenerationOptions
                {
                    ProviderKind = lp.ProviderMode switch
                    {
                        "ollama" => LlmProviderKind.Ollama,
                        "openai_compatible" => LlmProviderKind.OpenAiCompatible,
                        "rest" => LlmProviderKind.GenericRest,
                        _ => LlmProviderKind.Mock
                    },
                    EndpointUrl = lp.EndpointUrl,
                    Model = lp.Model,
                    Temperature = lp.Temperature,
                    MaxTokens = lp.MaxTokens,
                    SystemPrompt = lp.SystemPrompt,
                    TimeoutSeconds = lp.TimeoutSeconds,
                    BearerEnvVarName = lp.BearerEnvVarName
                };
                ConnectionTestReport rep = await ProviderConnectionTester.TestLlmAsync(opts, "", promptF.value, cancellationToken: CancellationToken.None);
                outF.value = $"Mode={rep.ProviderMode} | Status={rep.Status} | Valid={rep.ValidAiResponseSucceeded} | Latency={rep.LatencyMs:F1}ms\n{rep.ErrorMessage}";
                setStatus($"Playground ({rep.ProviderMode}): {rep.Status}");
            }) { text = "Run Inference", style = { width = 160, marginTop = 6 } });
            scroll.Add(outF);
            return scroll;
        }

        public static VisualElement BuildSettingsDiagnosticsSection(Action<string> setStatus)
        {
            var scroll = new ScrollView { style = { flexGrow = 1, paddingLeft = 18, paddingRight = 18, paddingTop = 14 } };
            scroll.Add(new Label("Settings & Redacted Diagnostics") { style = { fontSize = 18, unityFontStyleAndWeight = FontStyle.Bold, marginBottom = 8 } });
            scroll.Add(new Button(() =>
            {
                ToolkitDiagnosticRegistry.Reset();
                setStatus("Cleared redacted diagnostics.");
            }) { text = "Clear Diagnostics", style = { width = 150, marginBottom = 8 } });

            foreach (DiagnosticEvent ev in ToolkitDiagnosticRegistry.GetEventsSnapshot())
            {
                scroll.Add(new Label($"[{ev.TimestampUtc:HH:mm:ss}] {ev.Source}: {ev.Message}") { style = { whiteSpace = WhiteSpace.Normal } });
            }
            return scroll;
        }
    }
}
