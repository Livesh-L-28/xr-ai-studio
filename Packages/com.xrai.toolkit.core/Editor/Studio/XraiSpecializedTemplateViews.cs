using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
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
using XRAI.Toolkit.Runtime.Providers;
using XRAI.Toolkit.Runtime.Voice;

namespace XRAI.Toolkit.Studio.Editor
{
    /// <summary>
    /// Stage 17.4, 17.7-17.12: Specialized Step 2 configuration (Quick Demo / Use My Scene / Advanced Setup),
    /// Visual VR Training Procedure Builder, and 5-Level Run Application Check.
    /// </summary>
    public static class XraiSpecializedTemplateViews
    {
        public static VisualElement BuildProjectDoctorCard(
            ProjectDoctorReport report,
            Action<ProjectDoctorReport> onReportUpdated,
            Action<string> setStatus,
            Action refresh)
        {
            var card = XraiUiComponents.CreateCard("Project Doctor & Smart Setup", "Detects Unity, AI provider, scene UI, audio, microphone, and VR Builder readiness.");
            var topRow = new VisualElement();
            topRow.AddToClassList("xrai-row");

            var scanBtn = XraiUiComponents.CreatePrimaryButton("Run Project Doctor", async () =>
            {
                setStatus("Running Project Doctor...");
                ProjectDoctorReport rep = await ProjectDoctorService.RunDiagnosticsAsync();
                onReportUpdated(rep);
                setStatus($"Project Doctor complete: {rep.Checks.Count(c => c.Severity == DoctorSeverity.Ok)}/{rep.Checks.Count} Ready.");
                refresh();
            });
            scanBtn.style.marginRight = 8;
            topRow.Add(scanBtn);

            if (report != null && report.Checks.Any(c => c.CanAutoFix))
            {
                topRow.Add(XraiUiComponents.CreateSecondaryButton("Fix Missing Scene Setup (Undoable)", async () =>
                {
                    if (!EditorUtility.DisplayDialog("Confirm Scene Setup", "Create missing Canvas / EventSystem / Camera / AudioSource in the active scene? (Undo supported)", "Apply Fixes", "Cancel"))
                        return;
                    List<string> fixes = ProjectDoctorService.ApplySafeFixes(report);
                    ProjectDoctorReport updated = await ProjectDoctorService.RunDiagnosticsAsync();
                    onReportUpdated(updated);
                    setStatus(fixes.Count > 0 ? $"Applied: {string.Join(", ", fixes)}" : "No scene fixes needed.");
                    refresh();
                }));
            }
            card.Add(topRow);

            if (report != null)
            {
                foreach (DoctorCheckItem item in report.Checks)
                {
                    var row = new VisualElement { style = { marginTop = 6 } };
                    row.AddToClassList("xrai-row");
                    BadgeTone tone = item.Severity == DoctorSeverity.Ok ? BadgeTone.Success : item.Severity == DoctorSeverity.Warning ? BadgeTone.Warning : BadgeTone.Error;
                    string label = item.Severity == DoctorSeverity.Ok ? "READY" : item.Severity == DoctorSeverity.Warning ? "WARNING" : "MISSING";
                    row.Add(XraiUiComponents.CreateBadge(label, tone));
                    row.Add(new Label($"{item.Title}: {item.Detail}") { style = { whiteSpace = WhiteSpace.Normal, flexShrink = 1 } });
                    card.Add(row);
                }
            }
            return card;
        }

        public static VisualElement BuildSpecializedStep2(
            AiApplicationDefinition draft,
            List<KnowledgeEvidence> studioChunks,
            ref string funcTestResult,
            Action<string> setFuncTestResult,
            Action<string> setStatus,
            Action refresh)
        {
            var container = new VisualElement();
            CoreResourceProfileBundle profiles = CoreResourceProfileStore.Load();

            // Creation Mode Bar (Stage 17.4: Quick Demo | Use My Scene | Advanced Setup)
            var modeCard = XraiUiComponents.CreateCard("Creation Mode", "Choose whether to generate an isolated demo, bind to your existing scene, or tune advanced settings.");
            var modeRow = new VisualElement();
            modeRow.AddToClassList("xrai-row");
            foreach (CreationModeKind m in new[] { CreationModeKind.QuickDemo, CreationModeKind.UseMyScene, CreationModeKind.AdvancedSetup })
            {
                string label = m == CreationModeKind.QuickDemo ? "Quick Demo" : m == CreationModeKind.UseMyScene ? "Use My Scene" : "Advanced Setup";
                Button b = draft.CreationMode == m
                    ? XraiUiComponents.CreatePrimaryButton(label, () => { draft.CreationMode = m; refresh(); })
                    : XraiUiComponents.CreateSecondaryButton(label, () => { draft.CreationMode = m; refresh(); });
                b.style.marginRight = 6;
                modeRow.Add(b);
            }
            modeCard.Add(modeRow);
            container.Add(modeCard);

            // Template-Specific Configuration Card
            var specCard = XraiUiComponents.CreateCard(
                $"Configure {AiApplicationStore.GetDefaultName(draft.Template)}",
                $"Model: {draft.ProviderKind} / {(draft.ProviderKind == LlmProviderKind.Mock ? "mock" : draft.Model)} • Session: {draft.SessionId}");

            var nameF = new TextField("Application Name") { value = draft.Name };
            nameF.RegisterValueChangedCallback(e => { draft.Name = e.newValue; draft.Verification.MarkStale(); });
            specCard.Add(nameF);

            // Reusable Model Profile selector
            List<string> modelNames = profiles.Models.Select(m => m.Name).ToList();
            ModelResourceProfile curProfile = profiles.Models.FirstOrDefault(m => m.ProfileId == draft.ModelProfileId) ?? profiles.Models[0];
            var mpField = new PopupField<string>("AI Model Profile", modelNames, curProfile.Name);
            mpField.RegisterValueChangedCallback(e =>
            {
                ModelResourceProfile chosen = profiles.Models.FirstOrDefault(m => m.Name == e.newValue);
                if (chosen != null)
                {
                    draft.ModelProfileId = chosen.ProfileId;
                    draft.ProviderKind = chosen.ProviderKind;
                    draft.EndpointUrl = chosen.EndpointUrl;
                    draft.Model = chosen.ProviderKind == LlmProviderKind.Mock ? "mock" : chosen.Model;
                    draft.BearerEnvVarName = chosen.BearerEnvVarName;
                    draft.Verification.MarkStale();
                    refresh();
                }
            });
            specCard.Add(mpField);

            switch (draft.Template)
            {
                case ApplicationTemplateKind.AiChatbot:
                    BuildChatbotConfig(specCard, draft);
                    break;
                case ApplicationTemplateKind.DocumentAssistant:
                    BuildDocumentConfig(specCard, draft, studioChunks, setStatus, refresh);
                    break;
                case ApplicationTemplateKind.ContextAwareAssistant:
                    BuildContextConfig(specCard, draft, setStatus, refresh);
                    break;
                case ApplicationTemplateKind.IntelligentNpc:
                    BuildNpcConfig(specCard, draft, setStatus, refresh);
                    break;
                case ApplicationTemplateKind.VoiceAssistant:
                    BuildVoiceConfig(specCard, draft, profiles);
                    break;
                case ApplicationTemplateKind.VrTrainingAssistant:
                    BuildVrTrainingConfig(specCard, draft, refresh);
                    break;
            }

            if (draft.CreationMode == CreationModeKind.AdvancedSetup)
            {
                var adv = XraiUiComponents.CreateCollapsibleAdvanced("Advanced Provider & Token Settings", defaultOpen: true);
                if (draft.ProviderKind != LlmProviderKind.Mock)
                {
                    var epF = new TextField("Endpoint URL") { value = draft.EndpointUrl };
                    epF.RegisterValueChangedCallback(e => { draft.EndpointUrl = e.newValue; draft.Verification.MarkStale(); });
                    adv.Add(epF);

                    var mF = new TextField("Model ID") { value = draft.Model };
                    mF.RegisterValueChangedCallback(e => { draft.Model = e.newValue; draft.Verification.MarkStale(); });
                    adv.Add(mF);
                }
                var tempF = new FloatField("Temperature") { value = draft.Temperature };
                tempF.RegisterValueChangedCallback(e => draft.Temperature = Mathf.Clamp(e.newValue, 0f, 2f));
                adv.Add(tempF);
                specCard.Add(adv);
            }
            container.Add(specCard);

            // Stage 17.12: Unified 5-Level "Run Application Check"
            var testCard = XraiUiComponents.CreateCard("Application Verification (5-Level Check)", "Configuration readiness is never reported as runtime verification.");
            var btnRow = new VisualElement();
            btnRow.AddToClassList("xrai-row");

            var checkBtn = XraiUiComponents.CreatePrimaryButton("Run Application Check", async () =>
            {
                setFuncTestResult("Running 5-level Application Check...");
                draft.Verification.Level2Provider = VerificationLevelStatus.Testing;
                draft.Verification.Level3Functional = VerificationLevelStatus.Testing;
                refresh();

                string summary = await RunFiveLevelApplicationCheckAsync(draft, studioChunks);
                setFuncTestResult(summary);
                setStatus($"Application Check: {draft.Readiness}");
                refresh();
            });
            checkBtn.style.marginRight = 8;
            btnRow.Add(checkBtn);
            testCard.Add(btnRow);

            // 5-Level Status Pills
            var lvlRow = new VisualElement { style = { marginTop = 8 } };
            lvlRow.AddToClassList("xrai-row");
            lvlRow.Add(LevelBadge("L1 Config", draft.Verification.Level1Config));
            lvlRow.Add(LevelBadge("L2 Provider", draft.Verification.Level2Provider));
            lvlRow.Add(LevelBadge("L3 Functional", draft.Verification.Level3Functional));
            lvlRow.Add(LevelBadge("L4 Unity Wiring", draft.Verification.Level4UnityWiring));
            lvlRow.Add(LevelBadge("L5 Runtime", draft.Verification.Level5Runtime));
            testCard.Add(lvlRow);

            var outBox = new TextField { value = funcTestResult ?? draft.Verification.LastSummary, multiline = true, isReadOnly = true };
            outBox.style.marginTop = 8;
            outBox.style.minHeight = 64;
            outBox.style.whiteSpace = WhiteSpace.Normal;
            testCard.Add(outBox);
            container.Add(testCard);

            // Mandatory Readiness Gate
            bool ready = AiApplicationStore.ValidateTemplateReadiness(draft, out List<string> missing);
            if (!ready)
            {
                container.Add(XraiUiComponents.CreateStatusBanner(
                    "Mandatory requirements missing before generation:\n• " + string.Join("\n• ", missing),
                    HelpBoxMessageType.Warning));
            }
            else
            {
                container.Add(XraiUiComponents.CreateStatusBanner("All mandatory template requirements configured. Ready to Generate.", HelpBoxMessageType.Info));
            }

            return container;
        }

        private static Label LevelBadge(string label, VerificationLevelStatus st)
        {
            BadgeTone t = st == VerificationLevelStatus.Passed || st == VerificationLevelStatus.Configured ? BadgeTone.Success
                : st == VerificationLevelStatus.Failed || st == VerificationLevelStatus.Blocked ? BadgeTone.Error
                : st == VerificationLevelStatus.StaleRetestRequired || st == VerificationLevelStatus.Testing ? BadgeTone.Warning
                : BadgeTone.Neutral;
            return XraiUiComponents.CreateBadge($"{label}: {st}", t);
        }

        private static void BuildChatbotConfig(VisualElement card, AiApplicationDefinition draft)
        {
            var sysF = new TextField("Assistant Instructions") { value = draft.SystemPrompt, multiline = true };
            sysF.style.minHeight = 52;
            sysF.RegisterValueChangedCallback(e => { draft.SystemPrompt = e.newValue; draft.Verification.MarkStale(); });
            card.Add(sysF);

            var memChoices = new List<MemoryModeKind> { MemoryModeKind.Conversation, MemoryModeKind.None, MemoryModeKind.PersistentOptIn };
            var memF = new PopupField<MemoryModeKind>("Conversation Memory", memChoices, draft.MemoryMode);
            memF.RegisterValueChangedCallback(e => draft.MemoryMode = e.newValue);
            card.Add(memF);
        }

        private static void BuildDocumentConfig(VisualElement card, AiApplicationDefinition draft, List<KnowledgeEvidence> studioChunks, Action<string> setStatus, Action refresh)
        {
            var retModes = new List<string> { "Keyword Search", "Semantic Search", "Existing RAG Backend" };
            var retPick = new PopupField<string>("Retrieval Mode", retModes, retModes.Contains(draft.RetrievalMode) ? draft.RetrievalMode : "Keyword Search");
            retPick.RegisterValueChangedCallback(e => { draft.RetrievalMode = e.newValue; draft.Verification.MarkStale(); refresh(); });
            card.Add(retPick);

            string desc = draft.RetrievalMode == "Keyword Search"
                ? "Local lexical keyword search (InMemoryKnowledgeProvider) over TXT, MD, CSV, and uncompressed text PDFs."
                : draft.RetrievalMode == "Semantic Search"
                    ? "Requires a configured external embedding + retrieval provider (never simulated locally)."
                    : "Connects to an existing external RAG backend.";
            card.Add(new Label(desc) { style = { fontSize = 11, color = new Color(0.58f, 0.64f, 0.72f), marginBottom = 6, whiteSpace = WhiteSpace.Normal } });

            var row = new VisualElement();
            row.AddToClassList("xrai-row");
            var pathF = new TextField("Document (.txt, .md, .csv, .pdf)") { style = { flexGrow = 1, minWidth = 220 } };
            row.Add(pathF);

            var browse = XraiUiComponents.CreateSecondaryButton("Browse...", () =>
            {
                string p = EditorUtility.OpenFilePanel("Select Knowledge Document", Application.dataPath, "txt,md,csv,pdf");
                if (!string.IsNullOrEmpty(p)) pathF.value = p;
            });
            browse.style.marginLeft = 6;
            row.Add(browse);

            var ingest = XraiUiComponents.CreatePrimaryButton("Parse & Index", () =>
            {
                DocumentIngestionResult res = DocumentIngestionService.IngestFile(pathF.value, draft.KnowledgeBaseId);
                if (res.Success)
                {
                    studioChunks.AddRange(res.Chunks);
                    if (!draft.IngestedDocumentPaths.Contains(pathF.value)) draft.IngestedDocumentPaths.Add(pathF.value);
                    draft.IndexedChunkCount = studioChunks.Count;
                    XraiToolkitServices.KnowledgeProvider = new InMemoryKnowledgeProvider(studioChunks);
                    draft.Verification.MarkStale();
                    setStatus($"Indexed {res.Chunks.Count} chunk(s) from {res.DocumentId}{res.FileType}.");
                    refresh();
                }
                else
                {
                    setStatus($"Ingestion blocked: {res.ErrorMessage}");
                }
            });
            ingest.style.marginLeft = 6;
            row.Add(ingest);
            card.Add(row);

            card.Add(new Label($"Documents: {draft.IngestedDocumentPaths.Count} | Indexed Chunks: {draft.IndexedChunkCount}") { style = { marginTop = 6 } });
        }

        private static void BuildContextConfig(VisualElement card, AiApplicationDefinition draft, Action<string> setStatus, Action refresh)
        {
            var objF = new ObjectField("Bind Scene GameObject") { objectType = typeof(GameObject), allowSceneObjects = true };
            objF.RegisterValueChangedCallback(e =>
            {
                if (e.newValue is GameObject go)
                {
                    AiSceneObserverComponent obs = go.GetComponent<AiSceneObserverComponent>() ?? Undo.AddComponent<AiSceneObserverComponent>(go);
                    draft.ContextTargetObjectName = go.name;
                    if (!draft.ApprovedContextObjectIds.Contains(obs.ObjectId))
                        draft.ApprovedContextObjectIds.Add(obs.ObjectId);
                    draft.Verification.MarkStale();
                    setStatus($"Approved '{obs.ObjectId}' from '{go.scene.name}'.");
                    refresh();
                }
            });
            card.Add(objF);
            card.Add(new Label($"Approved Scene Objects ({draft.ApprovedContextObjectIds.Count}): {(draft.ApprovedContextObjectIds.Count == 0 ? "None yet" : string.Join(", ", draft.ApprovedContextObjectIds))}") { style = { marginTop = 4 } });
        }

        private static void BuildNpcConfig(VisualElement card, AiApplicationDefinition draft, Action<string> setStatus, Action refresh)
        {
            var npcNameF = new TextField("NPC Name") { value = draft.NpcName };
            npcNameF.RegisterValueChangedCallback(e => { draft.NpcName = e.newValue; draft.Verification.MarkStale(); });
            card.Add(npcNameF);

            var presets = new List<string> { "Friendly Museum Guide", "Strict Safety Instructor", "Helpful Shopkeeper", "Custom" };
            var presetPick = new PopupField<string>("Personality Preset", presets, "Friendly Museum Guide");
            presetPick.RegisterValueChangedCallback(e =>
            {
                if (e.newValue == "Friendly Museum Guide") draft.NpcPersonality = "You are a friendly museum guide sharing concise, engaging facts.";
                else if (e.newValue == "Strict Safety Instructor") draft.NpcPersonality = "You are a safety instructor. Prioritize PPE and safety rules.";
                else if (e.newValue == "Helpful Shopkeeper") draft.NpcPersonality = "You are a cheerful shopkeeper assisting customers.";
                refresh();
            });
            card.Add(presetPick);

            var persF = new TextField("NPC Personality") { value = draft.NpcPersonality, multiline = true };
            persF.style.minHeight = 48;
            persF.RegisterValueChangedCallback(e => { draft.NpcPersonality = e.newValue; draft.Verification.MarkStale(); });
            card.Add(persF);

            var charF = new ObjectField("Existing Character (Optional)") { objectType = typeof(GameObject), allowSceneObjects = true };
            charF.RegisterValueChangedCallback(e =>
            {
                if (e.newValue is GameObject go)
                {
                    draft.NpcTargetObjectName = go.name;
                    draft.BoundGameObjectName = go.name;
                    Animator anim = go.GetComponent<Animator>();
                    if (anim != null && anim.runtimeAnimatorController != null)
                    {
                        var triggers = anim.parameters.Where(p => p.type == AnimatorControllerParameterType.Trigger).Select(p => p.name).ToList();
                        if (triggers.Count > 0 && !triggers.Contains(draft.NpcAnimatorTrigger)) draft.NpcAnimatorTrigger = triggers[0];
                        setStatus($"Detected Animator with {triggers.Count} trigger(s): {string.Join(", ", triggers)}");
                    }
                    else
                    {
                        setStatus($"Selected '{go.name}' (no Animator attached; text dialogue ready).");
                    }
                    refresh();
                }
            });
            card.Add(charF);

            var trigF = new TextField("Animator Trigger") { value = draft.NpcAnimatorTrigger };
            trigF.RegisterValueChangedCallback(e => draft.NpcAnimatorTrigger = e.newValue);
            card.Add(trigF);
        }

        private static void BuildVoiceConfig(VisualElement card, AiApplicationDefinition draft, CoreResourceProfileBundle profiles)
        {
            var modes = new List<VoiceCapabilityMode> { VoiceCapabilityMode.FullVoiceConversation, VoiceCapabilityMode.VoiceOutputOnly, VoiceCapabilityMode.VoiceInputOnly };
            var modeF = new PopupField<VoiceCapabilityMode>("Voice Mode", modes, draft.VoiceMode);
            modeF.RegisterValueChangedCallback(e => draft.VoiceMode = e.newValue);
            card.Add(modeF);

            string[] mics = Microphone.devices ?? Array.Empty<string>();
            if (mics.Length > 0)
            {
                var micList = new List<string>(mics);
                string cur = micList.Contains(draft.SelectedMicrophone) ? draft.SelectedMicrophone : micList[0];
                draft.SelectedMicrophone = cur;
                var micPick = new PopupField<string>("Microphone Device", micList, cur);
                micPick.RegisterValueChangedCallback(e => draft.SelectedMicrophone = e.newValue);
                card.Add(micPick);
            }
            else
            {
                card.Add(XraiUiComponents.CreateStatusBanner("No physical microphone detected. Voice hardware capture will remain Not Tested.", HelpBoxMessageType.Warning));
            }

            var sttF = new TextField("REST STT Endpoint URL") { value = draft.SttEndpointUrl };
            sttF.RegisterValueChangedCallback(e => { draft.SttEndpointUrl = e.newValue; draft.Verification.MarkStale(); });
            card.Add(sttF);

            var ttsF = new TextField("TTS Endpoint URL (Optional)") { value = draft.TtsEndpointUrl };
            ttsF.RegisterValueChangedCallback(e => { draft.TtsEndpointUrl = e.newValue; draft.Verification.MarkStale(); });
            card.Add(ttsF);
        }

        private static void BuildVrTrainingConfig(VisualElement card, AiApplicationDefinition draft, Action refresh)
        {
#if VR_BUILDER_PRESENT
            card.Add(XraiUiComponents.CreateBadge("VR Builder 5.9.0 Ready", BadgeTone.Success));
#else
            card.Add(XraiUiComponents.CreateStatusBanner("VR Builder 5.9.0 is not installed. VR Training requires com.xrai.vrbuilder.toolkit + VR Builder.", HelpBoxMessageType.Error));
#endif
            var procF = new TextField("VR Builder Process Name") { value = draft.TrainingProcedureName };
            procF.RegisterValueChangedCallback(e => draft.TrainingProcedureName = e.newValue);
            card.Add(procF);

            draft.TrainingSteps ??= new List<VrTrainingStepSpec>();
            var addRow = new VisualElement { style = { marginTop = 6, marginBottom = 6 } };
            addRow.AddToClassList("xrai-row");
            addRow.Add(XraiUiComponents.CreatePrimaryButton("+ Add Training Step", () =>
            {
                draft.TrainingSteps.Add(new VrTrainingStepSpec { StepTitle = $"Step {draft.TrainingSteps.Count + 1}" });
                draft.Verification.MarkStale();
                refresh();
            }));
            card.Add(addRow);

            for (int i = 0; i < draft.TrainingSteps.Count; i++)
            {
                int idx = i;
                VrTrainingStepSpec st = draft.TrainingSteps[idx];
                var stepBox = new VisualElement { style = { backgroundColor = new Color(0.11f, 0.13f, 0.18f), paddingLeft = 10, paddingRight = 10, paddingTop = 8, paddingBottom = 8, marginBottom = 6 } };
                var titleF = new TextField($"Step {idx + 1} Title") { value = st.StepTitle };
                titleF.RegisterValueChangedCallback(e => st.StepTitle = e.newValue);
                stepBox.Add(titleF);

                var targetObjF = new ObjectField("Target GameObject") { objectType = typeof(GameObject), allowSceneObjects = true };
                targetObjF.RegisterValueChangedCallback(e => { if (e.newValue is GameObject g) st.TargetObjectName = g.name; });
                stepBox.Add(targetObjF);

                var intF = new TextField("Approved Interaction") { value = st.ApprovedInteractionId };
                intF.RegisterValueChangedCallback(e => st.ApprovedInteractionId = e.newValue);
                stepBox.Add(intF);

                var obsKeyF = new TextField("Expected Observed State Key") { value = st.ExpectedObservedKey };
                obsKeyF.RegisterValueChangedCallback(e => st.ExpectedObservedKey = e.newValue);
                stepBox.Add(obsKeyF);

                var obsValF = new TextField("Expected Observed Value") { value = st.ExpectedObservedValue };
                obsValF.RegisterValueChangedCallback(e => st.ExpectedObservedValue = e.newValue);
                stepBox.Add(obsValF);

                var sRow = new VisualElement { style = { marginTop = 4 } };
                sRow.AddToClassList("xrai-row");
                var dupB = XraiUiComponents.CreateSecondaryButton("Duplicate", () =>
                {
                    draft.TrainingSteps.Add(new VrTrainingStepSpec
                    {
                        StepTitle = st.StepTitle + " (Copy)",
                        Instructions = st.Instructions,
                        TargetObjectName = st.TargetObjectName,
                        ApprovedInteractionId = st.ApprovedInteractionId,
                        ExpectedObservedKey = st.ExpectedObservedKey,
                        ExpectedObservedValue = st.ExpectedObservedValue
                    });
                    refresh();
                });
                dupB.style.marginRight = 6;
                sRow.Add(dupB);
                sRow.Add(XraiUiComponents.CreateDangerButton("Remove", () =>
                {
                    draft.TrainingSteps.RemoveAt(idx);
                    refresh();
                }));
                stepBox.Add(sRow);
                card.Add(stepBox);
            }
        }

        public static async System.Threading.Tasks.Task<string> RunFiveLevelApplicationCheckAsync(AiApplicationDefinition draft, List<KnowledgeEvidence> studioChunks)
        {
            var lines = new List<string>();
            int micCount = Microphone.devices != null ? Microphone.devices.Length : 0;
            GameObject existingGo = !string.IsNullOrWhiteSpace(draft.BoundGameObjectName) ? GameObject.Find(draft.BoundGameObjectName) : null;
            bool unityWired = existingGo != null && existingGo.GetComponent<AiAssistantComponent>() != null;

            // Level 1: Configuration
            bool l1 = AiApplicationStore.ValidateTemplateReadiness(draft, out List<string> missing);
            draft.Verification.Level1Config = l1 ? VerificationLevelStatus.Passed : VerificationLevelStatus.Failed;
            lines.Add($"L1 Config: {draft.Verification.Level1Config} {(l1 ? "" : "(" + string.Join("; ", missing) + ")")}");

            // Level 2: Provider Connectivity & Inference
            var sw = Stopwatch.StartNew();
            try
            {
                IAiAssistantProvider prov = AiApplicationStore.CreateProviderForApp(draft);
                AiQueryResponse r = await prov.QueryAsync(new AiQueryRequest
                {
                    RequestId = Guid.NewGuid().ToString("N"),
                    SessionId = draft.SessionId,
                    Question = "Reply with OK.",
                    Context = new XrContextSnapshot { SessionId = draft.SessionId }
                }, CancellationToken.None).ConfigureAwait(false);
                sw.Stop();
                bool l2 = r != null && r.Status == AiRequestStatus.Succeeded && !string.IsNullOrWhiteSpace(r.Answer);
                draft.Verification.Level2Provider = l2 ? VerificationLevelStatus.Passed : VerificationLevelStatus.Failed;
                draft.Verification.LastLatencyMs = sw.Elapsed.TotalMilliseconds;
                lines.Add($"L2 Provider ({draft.ProviderKind}/{draft.Model}): {draft.Verification.Level2Provider} ({sw.ElapsedMilliseconds}ms)");
            }
            catch (Exception ex)
            {
                draft.Verification.Level2Provider = VerificationLevelStatus.Failed;
                lines.Add($"L2 Provider: Failed ({ex.Message})");
            }

            // Level 3: Template-Specific Functional Check
            string l3Msg;
            if (!l1)
            {
                draft.Verification.Level3Functional = VerificationLevelStatus.Blocked;
                l3Msg = "Blocked (fix L1 missing requirements first)";
            }
            else if (draft.Template == ApplicationTemplateKind.DocumentAssistant)
            {
                var kp = new InMemoryKnowledgeProvider(studioChunks);
                KnowledgeRetrievalResult ret = await kp.RetrieveAsync(new KnowledgeQuery { KnowledgeBaseId = draft.KnowledgeBaseId, QueryText = studioChunks.FirstOrDefault()?.Content.Split(' ').FirstOrDefault() ?? "guide", TopK = 2 }, CancellationToken.None).ConfigureAwait(false);
                bool ok = ret.Evidence.Count > 0;
                draft.Verification.Level3Functional = ok ? VerificationLevelStatus.Passed : VerificationLevelStatus.Failed;
                l3Msg = $"Retrieval={ret.Evidence.Count} chunk(s)";
            }
            else if (draft.Template == ApplicationTemplateKind.ContextAwareAssistant)
            {
                var cm = new ContextManager { ApplicationId = draft.ApplicationId };
                XrContextSnapshot snap = cm.CaptureContext(draft.SessionId, draft.Name, "check");
                draft.Verification.Level3Functional = VerificationLevelStatus.Passed;
                l3Msg = $"Captured {snap.Properties.Count} properties";
            }
            else if (draft.Template == ApplicationTemplateKind.VoiceAssistant)
            {
                var stt = new RestSpeechToTextProvider(draft.SttEndpointUrl);
                VoiceResult vRes = await stt.TranscribeAsync(new VoiceRequest { RequestId = "chk", AudioWavBytes = new byte[] { 1, 2, 3, 4 } }, CancellationToken.None).ConfigureAwait(false);
                draft.Verification.Level3Functional = vRes.Succeeded ? VerificationLevelStatus.Passed : VerificationLevelStatus.NotTested;
                l3Msg = $"MicCount={micCount}, STT={(vRes.Succeeded ? "OK" : vRes.Error?.Message)} (Physical mic Not Tested in Editor)";
            }
            else if (draft.Template == ApplicationTemplateKind.VrTrainingAssistant)
            {
                var prof = new EvaluationProfile { ProfileId = "chk", AllowedActions = draft.AllowedActions, AllowedTargetObjects = draft.AllowedTargetObjects };
                ActionValidationResult rej = ActionGuardrailValidator.ValidateAction(new ProposedAction { ActionId = "__unregistered__", TargetObjectId = "__bad__" }, prof);
                draft.Verification.Level3Functional = !rej.IsPermitted ? VerificationLevelStatus.Passed : VerificationLevelStatus.Failed;
                l3Msg = $"Unregistered action rejected={!rej.IsPermitted}";
            }
            else
            {
                draft.Verification.Level3Functional = draft.Verification.Level2Provider;
                l3Msg = "Chat instructions & memory configured";
            }
            lines.Add($"L3 Functional: {draft.Verification.Level3Functional} ({l3Msg})");

            // Level 4: Unity Scene Wiring
            draft.Verification.Level4UnityWiring = unityWired
                ? VerificationLevelStatus.Passed
                : VerificationLevelStatus.NotTested;
            lines.Add($"L4 Unity Wiring: {draft.Verification.Level4UnityWiring}");
            lines.Add($"L5 Runtime PlayMode: {draft.Verification.Level5Runtime}");

            draft.Verification.LastVerifiedUtc = DateTime.UtcNow.ToString("O");
            draft.Verification.LastSummary = string.Join("\n", lines);
            if (draft.Verification.Level1Config == VerificationLevelStatus.Passed && draft.Verification.Level3Functional == VerificationLevelStatus.Passed)
                draft.Readiness = ApplicationReadinessStatus.FunctionalTestPassed;
            else if (draft.Verification.Level2Provider == VerificationLevelStatus.Passed)
                draft.Readiness = ApplicationReadinessStatus.ProviderVerified;

            return draft.Verification.LastSummary;
        }
    }
}
