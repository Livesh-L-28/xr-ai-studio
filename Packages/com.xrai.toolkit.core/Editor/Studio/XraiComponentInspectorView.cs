using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using XRAI.Toolkit.Components;
using XRAI.Toolkit.Runtime;
using XRAI.Toolkit.Runtime.Actions;
using XRAI.Toolkit.Runtime.Configuration;
using XRAI.Toolkit.Runtime.Context;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Memory;
using XRAI.Toolkit.Runtime.Prompts;
using XRAI.Toolkit.Runtime.Providers;
using XRAI.Toolkit.Runtime.Validation;
using XRAI.Toolkit.Runtime.Voice;
using XRAI.Toolkit.Runtime.Workflow;

namespace XRAI.Toolkit.Studio.Editor
{
    public sealed class XraiComponentInspectorView
    {
        private readonly ScrollView _scroll;
        private readonly Action<WorkflowNode> _onNodeChanged;
        private readonly Action<string> _onStatus;
        private readonly Dictionary<string, (string Text, bool IsError)> _nodeTestResults = new Dictionary<string, (string, bool)>(StringComparer.Ordinal);
        private bool _advancedMode;
        private GameObject _pickedContextObject;
        private LlmProviderProfileAsset _assignedLlmProfile;

        private (string Text, bool IsError) GetNodeTestResult(string nodeId)
        {
            if (!string.IsNullOrEmpty(nodeId) && _nodeTestResults.TryGetValue(nodeId, out var res)) return res;
            return ("Not tested yet.", false);
        }

        private void SetNodeTestResult(string nodeId, string text, bool isError)
        {
            if (!string.IsNullOrEmpty(nodeId)) _nodeTestResults[nodeId] = (text ?? string.Empty, isError);
        }

        public XraiComponentInspectorView(ScrollView scroll, Action<WorkflowNode> onNodeChanged, Action<string> onStatus)
        {
            _scroll = scroll;
            _onNodeChanged = onNodeChanged;
            _onStatus = onStatus;
        }

        public void Render(WorkflowNode node)
        {
            _scroll.Clear();
            if (node == null)
            {
                var empty = new Label("Select a component node on the canvas to inspect and edit its configuration.");
                empty.style.color = new Color(0.58f, 0.64f, 0.72f);
                empty.style.whiteSpace = WhiteSpace.Normal;
                empty.style.marginTop = 12;
                _scroll.Add(empty);
                return;
            }

            ComponentNodeDefinition def = WorkflowComponentRegistry.Find(node.NodeType);
            var titleLbl = new Label(def?.DisplayName ?? node.NodeType);
            titleLbl.style.fontSize = 14;
            titleLbl.style.unityFontStyleAndWeight = FontStyle.Bold;
            titleLbl.style.color = XraiEditorTheme.Current.PrimaryText;
            _scroll.Add(titleLbl);

            var modeRow = new VisualElement { style = { flexDirection = FlexDirection.Row, justifyContent = Justify.SpaceBetween, alignItems = Align.Center, marginTop = 4 } };
            var modeToggle = new Toggle("Advanced Mode") { value = _advancedMode };
            modeToggle.RegisterValueChangedCallback(e => { _advancedMode = e.newValue; Render(node); });
            modeRow.Add(modeToggle);
            _scroll.Add(modeRow);

            if (!string.IsNullOrWhiteSpace(def?.Description))
            {
                var desc = new Label(def.Description);
                desc.style.fontSize = 11;
                desc.style.color = new Color(0.58f, 0.64f, 0.72f);
                desc.style.whiteSpace = WhiteSpace.Normal;
                desc.style.marginTop = 4;
                _scroll.Add(desc);
            }

            if (def != null && !def.IsAvailable)
            {
                var warnBox = new VisualElement();
                warnBox.AddToClassList("xrai-section-box");
                warnBox.style.borderLeftWidth = 3;
                warnBox.style.borderLeftColor = new Color(0.984f, 0.749f, 0.141f);
                var warnLbl = new Label($"Unavailable: {def.UnavailableReason}");
                warnLbl.style.color = new Color(0.984f, 0.749f, 0.141f);
                warnLbl.style.whiteSpace = WhiteSpace.Normal;
                warnLbl.style.fontSize = 11;
                warnBox.Add(warnLbl);
                _scroll.Add(warnBox);
                return;
            }

            AddTextField("Title", node.Title, v => { node.Title = v; _onNodeChanged?.Invoke(node); });
            XraiProfileInspectorHelper.RenderProfileSection(_scroll, node, _onNodeChanged, () => Render(node));

            switch (node.NodeType)
            {
                case "llm":
                    RenderLlmInspector(node);
                    break;
                case "system_prompt":
                    RenderSystemPromptInspector(node);
                    break;
                case "text_input":
                    AddTextField("Sample Input Text", node.SampleInputText, v => { node.SampleInputText = v; _onNodeChanged?.Invoke(node); }, multiline: true);
                    break;
                case "input_router":
                    RenderInputRouterInspector(node);
                    break;
                case "rag":
                    RenderRagInspector(node);
                    break;
                case "scene_context":
                    RenderSceneContextInspector(node);
                    break;
                case "multi_agent":
                    AddIntField("Maximum Agent Steps", node.MultiAgentMaxSteps, v => { node.MultiAgentMaxSteps = Mathf.Clamp(v, 1, 256); _onNodeChanged?.Invoke(node); });
                    AddTextField("Total Agent Time Budget (seconds)", node.MultiAgentTimeBudgetSeconds.ToString("F1"), v => { if (float.TryParse(v, out float seconds)) { node.MultiAgentTimeBudgetSeconds = Mathf.Clamp(seconds, 0.1f, 3600f); _onNodeChanged?.Invoke(node); } });
                    _scroll.Add(new HelpBox("Register actual agent providers with WorkflowRunner.Dispatcher.MultiAgent. A connected RAG node must retrieve evidence before agents execute.", HelpBoxMessageType.Info));
                    break;
                case "memory":
                    RenderMemoryInspector(node);
                    break;
                case "structured_validation":
                    RenderStructuredValidationInspector(node);
                    break;
                case "microphone":
                    RenderMicrophoneInspector(node);
                    break;
                case "speech_to_text":
                    RenderSttInspector(node);
                    break;
                case "text_to_speech":
                    RenderTtsInspector(node);
                    break;
                case "audio_output":
                    RenderAudioOutputInspector(node);
                    break;
                case "highlight":
                    AddTextField("Default Target ID (optional)", node.HighlightTargetId, v => { node.HighlightTargetId = v; _onNodeChanged?.Invoke(node); });
                    AddTextField("Duration (sec)", node.HighlightDuration.ToString("F1"), v => { if (float.TryParse(v, out float d)) { node.HighlightDuration = Mathf.Clamp(d, 0.5f, 60f); _onNodeChanged?.Invoke(node); } });
                    break;
                case "approved_action":
                    RenderApprovedActionInspector(node);
                    break;
                case "vr_procedure":
                    AddTextField("VR Procedure Name", node.VrProcedureName, v => { node.VrProcedureName = v; _onNodeChanged?.Invoke(node); });
                    break;
            }
        }

        private void RenderSystemPromptInspector(WorkflowNode node)
        {
            AddTextField("Role", node.SystemRole, v => { node.SystemRole = v; _onNodeChanged?.Invoke(node); });
            AddTextField("Instructions", node.SystemPrompt, v => { node.SystemPrompt = v; _onNodeChanged?.Invoke(node); }, multiline: true);
            if (_advancedMode)
            {
                var advPrompt = new Foldout { text = "Prompt Template (Advanced)", value = true, style = { marginTop = 8 } };
                AddTextFieldTo(advPrompt, "Template ({role}, {instructions}, {scene}, {date})", node.PromptTemplate, v => { node.PromptTemplate = v; _onNodeChanged?.Invoke(node); }, multiline: true);
                _scroll.Add(advPrompt);
            }
            var testBtn = new Button(() =>
            {
                var profile = XraiProfileInspectorHelper.ResolveProfileAsset<SystemPromptTemplateAsset>(node);
                var sp = XraiConfigResolver.ResolveSystemPrompt(node, profile);
                string assembled = SystemPromptAssembler.BuildSystemPrompt(new SystemPromptConfig { Role = sp.role, Instructions = sp.instructions, Template = sp.template }, UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
                SetNodeTestResult(node.NodeId, assembled, false);
                Render(node);
            }) { text = "Preview Assembled Prompt" };
            testBtn.AddToClassList("xrai-tb-btn-primary");
            testBtn.style.marginLeft = 0;
            testBtn.style.marginTop = 8;
            _scroll.Add(testBtn);
            AppendTestResultBox(node.NodeId);
        }

        private void RenderStructuredValidationInspector(WorkflowNode node)
        {
            StructuredSchemaAsset schemaAsset = null;
            if (!string.IsNullOrWhiteSpace(node.StructuredSchemaGuid))
            {
                string path = AssetDatabase.GUIDToAssetPath(node.StructuredSchemaGuid);
                if (!string.IsNullOrWhiteSpace(path)) schemaAsset = AssetDatabase.LoadAssetAtPath<StructuredSchemaAsset>(path);
            }

            var schemaLbl = new Label("Structured Schema Asset");
            schemaLbl.AddToClassList("xrai-field-label");
            _scroll.Add(schemaLbl);
            var schemaField = new ObjectField { objectType = typeof(StructuredSchemaAsset), value = schemaAsset, allowSceneObjects = false };
            schemaField.RegisterValueChangedCallback(e =>
            {
                var chosen = e.newValue as StructuredSchemaAsset;
                node.StructuredSchemaGuid = chosen != null ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(chosen)) : string.Empty;
                _onNodeChanged?.Invoke(node);
                Render(node);
            });
            _scroll.Add(schemaField);

            var createSchemaBtn = new Button(() =>
            {
                if (!AssetDatabase.IsValidFolder("Assets/XRAI")) AssetDatabase.CreateFolder("Assets", "XRAI");
                if (!AssetDatabase.IsValidFolder("Assets/XRAI/Schemas")) AssetDatabase.CreateFolder("Assets/XRAI", "Schemas");
                var created = ScriptableObject.CreateInstance<StructuredSchemaAsset>();
                created.schemaName = "ResponseSchema";
                string path = AssetDatabase.GenerateUniqueAssetPath("Assets/XRAI/Schemas/ResponseSchema.asset");
                AssetDatabase.CreateAsset(created, path);
                AssetDatabase.SaveAssets();
                node.StructuredSchemaGuid = AssetDatabase.AssetPathToGUID(path);
                Selection.activeObject = created;
                _onNodeChanged?.Invoke(node);
                Render(node);
            }) { text = "Create Schema Asset" };
            createSchemaBtn.AddToClassList("xrai-tb-btn");
            createSchemaBtn.style.marginLeft = 0;
            createSchemaBtn.style.marginTop = 4;
            _scroll.Add(createSchemaBtn);

            var strictToggle = new Toggle("Strict Schema Validation") { value = node.StrictValidation, style = { marginTop = 6 } };
            strictToggle.RegisterValueChangedCallback(e => { node.StrictValidation = e.newValue; _onNodeChanged?.Invoke(node); });
            _scroll.Add(strictToggle);
            AddIntField("Max Validation Retries", node.MaxValidationRetries, v => { node.MaxValidationRetries = Mathf.Clamp(v, 0, 5); _onNodeChanged?.Invoke(node); });
            AddTextField("Sample JSON to Validate", node.TestSchemaJsonInput, v => { node.TestSchemaJsonInput = v; _onNodeChanged?.Invoke(node); }, multiline: true);

            var testBtn = new Button(() =>
            {
                var res = SchemaValidatorEngine.ValidateAgainstSchema(node.TestSchemaJsonInput, schemaAsset);
                SetNodeTestResult(node.NodeId, res.IsValid ? "Valid JSON against schema." : $"Invalid: {string.Join("; ", res.Errors)}", !res.IsValid);
                Render(node);
            }) { text = "Test Validation" };
            testBtn.AddToClassList("xrai-tb-btn-primary");
            testBtn.style.marginLeft = 0;
            testBtn.style.marginTop = 6;
            _scroll.Add(testBtn);
            AppendTestResultBox(node.NodeId);
        }

        private void RenderMicrophoneInspector(WorkflowNode node)
        {
            var devices = AiMicrophoneRecorder.GetAvailableDevices();
            var devInfo = new Label(devices.Length == 0
                ? "No microphone devices detected."
                : $"Detected devices ({devices.Length}): {string.Join(", ", devices)}");
            devInfo.style.fontSize = 11;
            devInfo.style.whiteSpace = WhiteSpace.Normal;
            devInfo.style.color = devices.Length == 0 ? new Color(0.984f, 0.749f, 0.141f) : new Color(0.204f, 0.827f, 0.600f);
            devInfo.style.marginTop = 8;
            _scroll.Add(devInfo);

            if (devices.Length > 0)
            {
                var choices = new List<string> { "(Default)" };
                choices.AddRange(devices);
                int idx = string.IsNullOrWhiteSpace(node.AudioDeviceName) ? 0 : Math.Max(0, choices.IndexOf(node.AudioDeviceName));
                var dd = new PopupField<string>("Device", choices, idx);
                dd.RegisterValueChangedCallback(e =>
                {
                    node.AudioDeviceName = e.newValue == "(Default)" ? string.Empty : e.newValue;
                    _onNodeChanged?.Invoke(node);
                });
                _scroll.Add(dd);
            }
            AddTextField("Audio Device Name (blank = default)", node.AudioDeviceName, v => { node.AudioDeviceName = v; _onNodeChanged?.Invoke(node); });
            AddIntField("Max Recording (sec)", node.MaxRecordingSeconds, v => { node.MaxRecordingSeconds = Mathf.Clamp(v, 1, 60); _onNodeChanged?.Invoke(node); });
            if (_advancedMode)
            {
                AddIntField("Sample Rate (Hz)", node.MicrophoneSampleRate, v => { node.MicrophoneSampleRate = Mathf.Clamp(v, 8000, 48000); _onNodeChanged?.Invoke(node); });
                var trimToggle = new Toggle("Trim Leading/Trailing Silence") { value = node.MicrophoneTrimSilence, style = { marginTop = 6 } };
                trimToggle.RegisterValueChangedCallback(e => { node.MicrophoneTrimSilence = e.newValue; _onNodeChanged?.Invoke(node); });
                _scroll.Add(trimToggle);
                AddTextField("VAD Threshold", node.MicrophoneVadThreshold.ToString("F4"), v => { if (float.TryParse(v, out float f)) { node.MicrophoneVadThreshold = Mathf.Clamp(f, 0.0001f, 0.5f); _onNodeChanged?.Invoke(node); } });
            }
            var testBtn = new Button(() =>
            {
                var devs = AiMicrophoneRecorder.GetAvailableDevices();
                SetNodeTestResult(node.NodeId, devs.Length > 0 ? $"Mic ready: {string.Join(", ", devs)}" : "No microphone hardware detected.", devs.Length == 0);
                Render(node);
            }) { text = "Check Microphone Hardware" };
            testBtn.AddToClassList("xrai-tb-btn-primary");
            testBtn.style.marginLeft = 0;
            testBtn.style.marginTop = 8;
            _scroll.Add(testBtn);
            AppendTestResultBox(node.NodeId);
        }

        private void RenderSttInspector(WorkflowNode node)
        {
            AddTextField("STT Endpoint URL", node.SttEndpointUrl, v => { node.SttEndpointUrl = v; _onNodeChanged?.Invoke(node); });
            var presetBtn = new Button(() =>
            {
                node.SttEndpointUrl = "http://127.0.0.1:8781/stt";
                node.OverrideProfileSettings = true;
                _onNodeChanged?.Invoke(node);
                Render(node);
            }) { text = "Use Local Faster-Whisper (127.0.0.1:8781)" };
            presetBtn.AddToClassList("xrai-tb-btn");
            presetBtn.style.marginLeft = 0;
            presetBtn.style.marginTop = 4;
            _scroll.Add(presetBtn);

            AddTextField("Language", node.Language, v => { node.Language = v; _onNodeChanged?.Invoke(node); });
            if (_advancedMode)
            {
                AddTextField("STT Model (e.g. base, small)", node.SttModel, v => { node.SttModel = v; _onNodeChanged?.Invoke(node); });
                AddTextField("Timeout (sec)", node.SttTimeoutSeconds.ToString("F0"), v => { if (float.TryParse(v, out float t)) { node.SttTimeoutSeconds = Mathf.Clamp(t, 2f, 120f); _onNodeChanged?.Invoke(node); } });
            }
            var testBtn = new Button(async () =>
            {
                var sttProfile = XraiProfileInspectorHelper.ResolveProfileAsset<SttProviderProfileAsset>(node);
                var cfg = XraiConfigResolver.ResolveSttSettings(node, sttProfile);
                SetNodeTestResult(node.NodeId, $"Testing STT at {cfg.endpoint}...", false);
                Render(node);
                byte[] sampleWav = WavUtility.EncodePcm16Wav(new float[16000], 1, 16000);
                var provider = new RestSpeechToTextProvider(cfg.endpoint);
                var res = await provider.TranscribeAsync(new VoiceRequest { AudioWavBytes = sampleWav, Language = cfg.language, SessionId = "inspector-test" }, CancellationToken.None);
                EditorApplication.delayCall += () =>
                {
                    SetNodeTestResult(node.NodeId, res.Succeeded ? $"STT OK: \"{res.Transcript}\"" : $"STT Response: {res.Error?.Code} {res.Error?.Message}", !res.Succeeded && res.Error?.Code != "EMPTY_TRANSCRIPT");
                    Render(node);
                };
            }) { text = "Test STT Endpoint" };
            testBtn.AddToClassList("xrai-tb-btn-primary");
            testBtn.style.marginLeft = 0;
            testBtn.style.marginTop = 8;
            _scroll.Add(testBtn);
            AppendTestResultBox(node.NodeId);
        }

        private void RenderTtsInspector(WorkflowNode node)
        {
            var optionalSpeech = new Toggle("Allow explicit text-only fallback if TTS fails") { value = node.TtsOptional };
            optionalSpeech.RegisterValueChangedCallback(e => { node.TtsOptional = e.newValue; _onNodeChanged?.Invoke(node); });
            _scroll.Add(optionalSpeech);
            AddTextField("TTS Endpoint URL", node.TtsEndpointUrl, v => { node.TtsEndpointUrl = v; _onNodeChanged?.Invoke(node); });
            var presetBtn = new Button(() =>
            {
                node.TtsEndpointUrl = "http://127.0.0.1:8782/tts";
                if (string.IsNullOrWhiteSpace(node.VoiceId) || node.VoiceId == "default") node.VoiceId = "af_heart";
                node.OverrideProfileSettings = true;
                _onNodeChanged?.Invoke(node);
                Render(node);
            }) { text = "Use Local Kokoro TTS (127.0.0.1:8782)" };
            presetBtn.AddToClassList("xrai-tb-btn");
            presetBtn.style.marginLeft = 0;
            presetBtn.style.marginTop = 4;
            _scroll.Add(presetBtn);

            AddTextField("Voice ID", node.VoiceId, v => { node.VoiceId = v; _onNodeChanged?.Invoke(node); });
            AddTextField("Language", node.Language, v => { node.Language = v; _onNodeChanged?.Invoke(node); });
            AddTextField("Speech Rate", node.SpeechRate.ToString("F2"), v => { if (float.TryParse(v, out float r)) { node.SpeechRate = Mathf.Clamp(r, 0.5f, 2.0f); _onNodeChanged?.Invoke(node); } });
            if (_advancedMode)
            {
                var splitToggle = new Toggle("Split Sentences Before Synthesis") { value = node.TtsSplitSentences, style = { marginTop = 6 } };
                splitToggle.RegisterValueChangedCallback(e => { node.TtsSplitSentences = e.newValue; _onNodeChanged?.Invoke(node); });
                _scroll.Add(splitToggle);
            }
            var testBtn = new Button(async () =>
            {
                var ttsProfile = XraiProfileInspectorHelper.ResolveProfileAsset<TtsProviderProfileAsset>(node);
                var cfg = XraiConfigResolver.ResolveTtsSettings(node, ttsProfile);
                SetNodeTestResult(node.NodeId, $"Testing TTS at {cfg.endpoint}...", false);
                Render(node);
                var provider = new RestTextToSpeechProvider(cfg.endpoint, new VoiceConfiguration { VoiceId = cfg.voiceId, Language = cfg.language, SpeechRate = cfg.speed });
                var res = await provider.SynthesizeAsync(new VoiceRequest { Text = "XR AI Studio voice check.", VoiceId = cfg.voiceId, Language = cfg.language, SessionId = "inspector-test" }, CancellationToken.None);
                EditorApplication.delayCall += () =>
                {
                    SetNodeTestResult(node.NodeId, res.Succeeded ? $"TTS OK: {res.SynthesizedAudioWav?.Length ?? 0} WAV bytes ({res.LatencyMs:F0} ms)" : $"TTS Error: {res.Error?.Code} {res.Error?.Message}", !res.Succeeded);
                    Render(node);
                };
            }) { text = "Test TTS Synthesis" };
            testBtn.AddToClassList("xrai-tb-btn-primary");
            testBtn.style.marginLeft = 0;
            testBtn.style.marginTop = 8;
            _scroll.Add(testBtn);
            AppendTestResultBox(node.NodeId);
        }

        private void RenderApprovedActionInspector(WorkflowNode node)
        {
            var registry = XraiToolkitServices.ActionRegistry;
            var registered = registry?.All;
            if (registered != null && registered.Count > 0)
            {
                var names = registered.Select(a => a.ActionId).ToList();
                int idx = Math.Max(0, names.IndexOf(node.ApprovedActionId));
                var dd = new PopupField<string>("Registered Actions", names, idx);
                dd.RegisterValueChangedCallback(e => { node.ApprovedActionId = e.newValue; _onNodeChanged?.Invoke(node); Render(node); });
                _scroll.Add(dd);
            }
            AddTextField("Approved Action ID", node.ApprovedActionId, v => { node.ApprovedActionId = v; _onNodeChanged?.Invoke(node); });
            _scroll.Add(new HelpBox("Actions that require confirmation must receive a one-use approval from the application's confirmation UI at runtime.", HelpBoxMessageType.Info));

            var testBtn = new Button(() =>
            {
                AiActionDefinition def = null;
                bool exists = registry != null && registry.TryGet(node.ApprovedActionId, out def);
                SetNodeTestResult(node.NodeId, exists ? $"Action '{def.ActionId}' registered (Confirm={def.RequiresConfirmation})." : (registry == null ? "No active ActionRegistry yet (will validate at runtime)." : $"Action '{node.ApprovedActionId}' is NOT registered in active ActionRegistry."), registry != null && !exists);
                Render(node);
            }) { text = "Validate Action Registration" };
            testBtn.AddToClassList("xrai-tb-btn-primary");
            testBtn.style.marginLeft = 0;
            testBtn.style.marginTop = 8;
            _scroll.Add(testBtn);
            AppendTestResultBox(node.NodeId);
        }

        private void AppendTestResultBox(string nodeId)
        {
            var res = GetNodeTestResult(nodeId);
            if (string.IsNullOrWhiteSpace(res.Text)) return;
            var box = new VisualElement();
            box.AddToClassList("xrai-section-box");
            box.style.marginTop = 8;
            var lbl = new Label(res.Text) { style = { fontSize = 11, whiteSpace = WhiteSpace.Normal, color = res.IsError ? new Color(0.937f, 0.267f, 0.267f) : new Color(0.204f, 0.827f, 0.600f) } };
            box.Add(lbl);
            _scroll.Add(box);
        }

        private void RenderAudioOutputInspector(WorkflowNode node)
        {
            AudioSource bound = !string.IsNullOrWhiteSpace(node.AudioSourceObjectName)
                ? GameObject.Find(node.AudioSourceObjectName)?.GetComponent<AudioSource>()
                : null;

            var srcLbl = new Label("Target AudioSource (Drag & Drop)");
            srcLbl.AddToClassList("xrai-field-label");
            _scroll.Add(srcLbl);

            var objField = new ObjectField { objectType = typeof(AudioSource), value = bound, allowSceneObjects = true };
            objField.RegisterValueChangedCallback(e =>
            {
                var src = e.newValue as AudioSource;
                node.AudioSourceObjectName = src != null ? src.gameObject.name : string.Empty;
                _onNodeChanged?.Invoke(node);
                Render(node);
            });
            _scroll.Add(objField);

            if (bound == null)
            {
                var createBtn = new Button(() =>
                {
                    if (EditorUtility.DisplayDialog("Create AudioSource", "Create a new 'XRAI_AudioOutput' GameObject with an AudioSource and bind it to this node?", "Create", "Cancel"))
                    {
                        var go = new GameObject("XRAI_AudioOutput");
                        Undo.RegisterCreatedObjectUndo(go, "Create XRAI AudioSource");
                        var src = Undo.AddComponent<AudioSource>(go);
                        src.playOnAwake = false;
                        node.AudioSourceObjectName = go.name;
                        SetNodeTestResult(node.NodeId, $"Created and bound AudioSource on '{go.name}'.", false);
                        _onNodeChanged?.Invoke(node);
                        Render(node);
                    }
                }) { text = "Create AudioSource" };
                createBtn.AddToClassList("xrai-tb-btn");
                createBtn.style.marginLeft = 0;
                createBtn.style.marginTop = 4;
                _scroll.Add(createBtn);
            }

            var volLbl = new Label($"Volume ({node.AudioVolume:F2})");
            volLbl.AddToClassList("xrai-field-label");
            _scroll.Add(volLbl);
            var volSlider = new Slider(0f, 1f) { value = node.AudioVolume };
            volSlider.RegisterValueChangedCallback(e =>
            {
                node.AudioVolume = e.newValue;
                volLbl.text = $"Volume ({node.AudioVolume:F2})";
                if (bound != null) bound.volume = node.AudioVolume;
                _onNodeChanged?.Invoke(node);
            });
            _scroll.Add(volSlider);

            var muteToggle = new Toggle("Mute") { value = node.AudioMute, style = { marginTop = 6 } };
            muteToggle.RegisterValueChangedCallback(e =>
            {
                node.AudioMute = e.newValue;
                if (bound != null) bound.mute = node.AudioMute;
                _onNodeChanged?.Invoke(node);
            });
            _scroll.Add(muteToggle);

            var spatialModes = new List<string> { "2D (Screen)", "3D (Spatial)" };
            int sIdx = node.AudioSpatialBlend >= 0.5f ? 1 : 0;
            var spLbl = new Label("Spatial Audio");
            spLbl.AddToClassList("xrai-field-label");
            _scroll.Add(spLbl);
            var spDrop = new PopupField<string>(spatialModes, sIdx);
            spDrop.RegisterValueChangedCallback(e =>
            {
                node.AudioSpatialBlend = e.newValue.StartsWith("3D") ? 1f : 0f;
                if (bound != null) bound.spatialBlend = node.AudioSpatialBlend;
                _onNodeChanged?.Invoke(node);
            });
            _scroll.Add(spDrop);

            var autoPlayToggle = new Toggle("Automatic Playback") { value = node.AudioAutoPlay, style = { marginTop = 6 } };
            autoPlayToggle.RegisterValueChangedCallback(e => { node.AudioAutoPlay = e.newValue; _onNodeChanged?.Invoke(node); });
            _scroll.Add(autoPlayToggle);

            var spdLbl = new Label($"Playback Speed ({node.AudioPlaybackSpeed:F2}x)");
            spdLbl.AddToClassList("xrai-field-label");
            _scroll.Add(spdLbl);
            var spdSlider = new Slider(0.5f, 2f) { value = node.AudioPlaybackSpeed };
            spdSlider.RegisterValueChangedCallback(e =>
            {
                node.AudioPlaybackSpeed = e.newValue;
                spdLbl.text = $"Playback Speed ({node.AudioPlaybackSpeed:F2}x)";
                if (bound != null) bound.pitch = node.AudioPlaybackSpeed;
                _onNodeChanged?.Invoke(node);
            });
            _scroll.Add(spdSlider);

            var intToggle = new Toggle("Interrupt Previous Playback") { value = node.AudioInterruptPrevious, style = { marginTop = 6 } };
            intToggle.RegisterValueChangedCallback(e => { node.AudioInterruptPrevious = e.newValue; _onNodeChanged?.Invoke(node); });
            _scroll.Add(intToggle);

            var ctrlRow = new VisualElement { style = { flexDirection = FlexDirection.Row, flexWrap = Wrap.Wrap, marginTop = 8 } };
            ctrlRow.Add(MakeSmallBtn("Play", () => { if (bound != null && bound.clip != null) bound.Play(); }));
            ctrlRow.Add(MakeSmallBtn("Pause", () => { if (bound != null) bound.Pause(); }));
            ctrlRow.Add(MakeSmallBtn("Resume", () => { if (bound != null) bound.UnPause(); }));
            ctrlRow.Add(MakeSmallBtn("Stop", () => { if (bound != null) bound.Stop(); }));
            ctrlRow.Add(MakeSmallBtn("Replay", () => { if (bound != null && bound.clip != null) { bound.Stop(); bound.Play(); } }));
            _scroll.Add(ctrlRow);

            var testBox = new VisualElement();
            testBox.AddToClassList("xrai-section-box");
            var testBtn = new Button(() =>
            {
                if (bound == null)
                {
                    SetNodeTestResult(node.NodeId, "Bind or create an AudioSource first.", true);
                }
                else
                {
                    bound.volume = node.AudioVolume;
                    bound.mute = node.AudioMute;
                    bound.spatialBlend = node.AudioSpatialBlend;
                    bound.pitch = node.AudioPlaybackSpeed;
                    SetNodeTestResult(node.NodeId, $"AudioSource '{bound.gameObject.name}' ready (Vol={bound.volume:F2}, Spatial={(bound.spatialBlend >= 0.5f ? "3D" : "2D")}, Playing={bound.isPlaying}).", false);
                }
                Render(node);
            }) { text = "Test Component" };
            testBtn.AddToClassList("xrai-tb-btn-primary");
            testBtn.style.marginLeft = 0;
            testBox.Add(testBtn);
            AddTestStatusLabel(testBox, node.NodeId);
            _scroll.Add(testBox);
        }

        private static Button MakeSmallBtn(string text, Action onClick)
        {
            var b = new Button(onClick) { text = text };
            b.AddToClassList("xrai-tb-btn");
            b.style.marginLeft = 0;
            b.style.marginRight = 4;
            b.style.marginBottom = 4;
            return b;
        }

        private void RenderInputRouterInspector(WorkflowNode node)
        {
            var modes = new List<string> { "automatic", "text_only", "voice_only" };
            int idx = Mathf.Max(0, modes.IndexOf(node.InputRoutingMode));

            var lbl = new Label("Routing Mode");
            lbl.AddToClassList("xrai-field-label");
            _scroll.Add(lbl);

            var drop = new PopupField<string>(modes, idx);
            drop.formatSelectedValueCallback = m => m switch
            {
                "text_only" => "Text Only",
                "voice_only" => "Voice Only",
                _ => "Automatic"
            };
            drop.formatListItemCallback = drop.formatSelectedValueCallback;
            drop.RegisterValueChangedCallback(e =>
            {
                node.InputRoutingMode = e.newValue;
                _onNodeChanged?.Invoke(node);
                Render(node);
            });
            _scroll.Add(drop);

            string hintText = node.InputRoutingMode switch
            {
                "text_only" => "Text Only: Always uses Playground / Text Query and ignores voice input.",
                "voice_only" => "Voice Only: Always requires Voice Query (Microphone + STT) and ignores text input.",
                _ => "Automatic: Uses the source that initiated the request (Send -> Text, Voice recording -> Microphone/STT)."
            };
            var hint = new Label(hintText)
            {
                style =
                {
                    fontSize = 11,
                    color = new Color(0.58f, 0.64f, 0.72f),
                    whiteSpace = WhiteSpace.Normal,
                    marginTop = 8
                }
            };
            _scroll.Add(hint);
        }

        private void RenderRagInspector(WorkflowNode node)
        {
            var modes = new List<string> { "lexical", "semantic", "hybrid", "external_rag", "graph" };
            int idx = Mathf.Max(0, modes.IndexOf(node.RetrievalMode));
            var modeLbl = new Label("Retrieval Mode");
            modeLbl.AddToClassList("xrai-field-label");
            _scroll.Add(modeLbl);

            var modeDrop = new PopupField<string>(modes, idx);
            modeDrop.RegisterValueChangedCallback(e => { node.RetrievalMode = e.newValue; _onNodeChanged?.Invoke(node); Render(node); });
            _scroll.Add(modeDrop);

            if (node.RetrievalMode == "graph")
            {
                AddIntField("Graph Maximum Hops", node.GraphMaximumHops, v => { node.GraphMaximumHops = Mathf.Clamp(v, 1, 4); _onNodeChanged?.Invoke(node); });
                _scroll.Add(new Label("Select a JSON array of source-attributed Subject/Predicate/Object facts. Filters are applied before graph traversal."));
            }
            AddTextField("Knowledge Base ID", node.KnowledgeBaseId, v => { node.KnowledgeBaseId = v; _onNodeChanged?.Invoke(node); });
            AddTextField("Document Path (.txt/.md/.csv/.pdf)", node.DocumentPath, v => { node.DocumentPath = v; _onNodeChanged?.Invoke(node); });
            AddTextField("Optional Document Parser URL", node.DocumentParserEndpoint, v => { node.DocumentParserEndpoint = v; _onNodeChanged?.Invoke(node); });
            AddTextField("Parser Credential Environment Variable", node.DocumentParserTokenEnvVar, v => { node.DocumentParserTokenEnvVar = v; _onNodeChanged?.Invoke(node); });
            _scroll.Add(new Label("Use the processing service /ingest/document endpoint for DOCX, HTML and compressed text PDFs. Scanned documents still require OCR."));

            var browseBtn = new Button(() =>
            {
                string picked = EditorUtility.OpenFilePanel("Select Knowledge Document", Application.dataPath, "txt,md,csv,pdf");
                if (!string.IsNullOrEmpty(picked)) { node.DocumentPath = picked; _onNodeChanged?.Invoke(node); Render(node); }
            }) { text = "Browse Document..." };
            browseBtn.AddToClassList("xrai-tb-btn");
            browseBtn.style.marginLeft = 0;
            browseBtn.style.marginTop = 6;
            _scroll.Add(browseBtn);

            if (node.RetrievalMode == "semantic" || node.RetrievalMode == "hybrid" || node.RetrievalMode == "external_rag")
            {
                AddTextField("Embedding Endpoint", node.EmbeddingEndpointUrl, v => { node.EmbeddingEndpointUrl = v; _onNodeChanged?.Invoke(node); });
                AddTextField("Ollama Embedding Model", node.EmbeddingModel, v => { node.EmbeddingModel = v; _onNodeChanged?.Invoke(node); });
            }

            if (node.RetrievalMode == "external_rag")
            {
                var backends = new List<string> { "faiss", "chroma", "qdrant", "pgvector" };
                _scroll.Add(new Label("External Vector Backend"));
                var backend = new PopupField<string>(backends, Mathf.Max(0, backends.IndexOf(node.VectorBackend)));
                backend.RegisterValueChangedCallback(e => { node.VectorBackend = e.newValue; _onNodeChanged?.Invoke(node); });
                _scroll.Add(backend);
                AddTextField("Vector Service URL", node.VectorServiceUrl, v => { node.VectorServiceUrl = v; _onNodeChanged?.Invoke(node); });
                AddTextField("Token Environment Variable (optional)", node.VectorTokenEnvVarName, v => { node.VectorTokenEnvVarName = v; _onNodeChanged?.Invoke(node); });
                _scroll.Add(new Button(() => IndexExternalRagAsync(node)) { text = "Index Document into Collection" });
                _scroll.Add(new Label("Index once, then retrieve from the existing collection. Delete obsolete document chunks before indexing a replacement."));
                var documentId = new TextField("Document ID to Delete");
                _scroll.Add(documentId);
                _scroll.Add(new Button(() => DeleteExternalRagAsync(node, documentId.value)) { text = "Delete Document Chunks" });
                _scroll.Add(new Button(() => DeleteExternalRagAsync(node, null)) { text = "Delete Entire Collection" });
            }

            AddIntField("Top K Passages", node.TopK, v => { node.TopK = Mathf.Clamp(v, 1, 20); _onNodeChanged?.Invoke(node); });

            AddTextField("Cross-Encoder Base URL (optional)", node.CrossEncoderEndpoint, v => { node.CrossEncoderEndpoint = v; _onNodeChanged?.Invoke(node); });
            AddTextField("Cross-Encoder Credential Environment", node.CrossEncoderCredentialEnv, v => { node.CrossEncoderCredentialEnv = v; _onNodeChanged?.Invoke(node); });
            AddIntField("Rerank Candidate Count", node.RerankCandidateCount, v => { node.RerankCandidateCount = Mathf.Clamp(v, 1, 32); _onNodeChanged?.Invoke(node); });

            var agentic = new Toggle("Agentic Evidence Review / Iterative Retrieval") { value = node.EnableAgenticRetrieval };
            agentic.RegisterValueChangedCallback(e => { node.EnableAgenticRetrieval = e.newValue; _onNodeChanged?.Invoke(node); });
            _scroll.Add(agentic);
            AddIntField("Agentic Maximum Attempts", node.AgenticRetrievalAttempts, v => { node.AgenticRetrievalAttempts = Mathf.Clamp(v,1,8); _onNodeChanged?.Invoke(node); });
            var modelTransform = new Toggle("Model Query Rewrite / Decomposition") { value = node.UseModelQueryTransform };
            modelTransform.RegisterValueChangedCallback(e => { node.UseModelQueryTransform = e.newValue; _onNodeChanged?.Invoke(node); });
            _scroll.Add(modelTransform);
            AddTextField("Query Planner Provider Mode", node.QueryTransformProviderMode, v => { node.QueryTransformProviderMode = v; _onNodeChanged?.Invoke(node); });
            AddTextField("Query Planner Endpoint", node.QueryTransformEndpoint, v => { node.QueryTransformEndpoint = v; _onNodeChanged?.Invoke(node); });
            AddTextField("Query Planner Model", node.QueryTransformModel, v => { node.QueryTransformModel = v; _onNodeChanged?.Invoke(node); });
            AddTextField("Query Planner Credential Environment", node.QueryTransformCredentialEnv, v => { node.QueryTransformCredentialEnv = v; _onNodeChanged?.Invoke(node); });

            var expand = new Toggle("Expand Query (lexical terms)") { value = node.ExpandRetrievalQuery };
            expand.RegisterValueChangedCallback(e => { node.ExpandRetrievalQuery = e.newValue; _onNodeChanged?.Invoke(node); });
            _scroll.Add(expand);
            var rerank = new Toggle("Rerank by Term Overlap") { value = node.LexicalReranking };
            rerank.RegisterValueChangedCallback(e => { node.LexicalReranking = e.newValue; _onNodeChanged?.Invoke(node); });
            _scroll.Add(rerank);
            AddIntField("Maximum Retrieval Queries", node.MaxRetrievalQueries, v => { node.MaxRetrievalQueries = Mathf.Clamp(v, 1, 8); _onNodeChanged?.Invoke(node); });
            AddIntField("Evidence Character Budget (0 = unlimited)", node.MaxEvidenceCharacters, v => { node.MaxEvidenceCharacters = Mathf.Max(0, v); _onNodeChanged?.Invoke(node); });
            AddTextField("Metadata Filters JSON", node.RetrievalFiltersJson, v => { node.RetrievalFiltersJson = v; _onNodeChanged?.Invoke(node); });
            _scroll.Add(new Label("Selection filters do not grant document access. Enforce caller permissions at the service boundary."));

            var advRag = new Foldout { text = "Chunking & Threshold", value = false, style = { marginTop = 8 } };
            AddIntFieldTo(advRag, "Chunk Size (chars)", node.ChunkSize, v => { node.ChunkSize = Mathf.Clamp(v, 80, 4000); _onNodeChanged?.Invoke(node); });
            AddIntFieldTo(advRag, "Chunk Overlap (chars)", node.ChunkOverlap, v => { node.ChunkOverlap = Mathf.Clamp(v, 0, 500); _onNodeChanged?.Invoke(node); });
            _scroll.Add(advRag);

            var testBox = new VisualElement();
            testBox.AddToClassList("xrai-section-box");
            var testBtn = new Button(() => TestRagAsync(node)) { text = "Test Retrieval" };
            testBtn.AddToClassList("xrai-tb-btn-primary");
            testBtn.style.marginLeft = 0;
            testBox.Add(testBtn);
            AddTestStatusLabel(testBox, node.NodeId);
            _scroll.Add(testBox);
        }

        private async void DeleteExternalRagAsync(WorkflowNode node, string documentId)
        {
            bool entireCollection = documentId == null;
            if (string.IsNullOrWhiteSpace(node.KnowledgeBaseId) || (!entireCollection && string.IsNullOrWhiteSpace(documentId)))
            {
                SetNodeTestResult(node.NodeId, "Collection and document ID are required for deletion.", true);
                Render(node);
                return;
            }
            if (!EditorUtility.DisplayDialog("Delete indexed data", entireCollection
                ? "Delete every document in the configured collection?" : "Delete all chunks belonging to this document?", "Delete", "Cancel")) return;
            try
            {
                using (var adapter = new HttpFaissVectorAdapter(node.VectorServiceUrl, backend: node.VectorBackend, tokenEnvVar: node.VectorTokenEnvVarName))
                {
                    string message = entireCollection
                        ? (await adapter.DeleteCollectionAsync(node.KnowledgeBaseId) ? "Collection deleted." : "Collection did not exist.")
                        : $"Deleted {await adapter.DeleteDocumentAsync(node.KnowledgeBaseId, documentId)} chunk(s).";
                    SetNodeTestResult(node.NodeId, message, false);
                }
            }
            catch (Exception ex)
            {
                SetNodeTestResult(node.NodeId, $"Deletion failed ({ex.GetType().Name}). Check service and authorization configuration.", true);
            }
            Render(node);
        }

        private async void IndexExternalRagAsync(WorkflowNode node)
        {
            try
            {
                int count = await WorkflowRunner.IndexExternalRagDocumentAsync(node, CancellationToken.None);
                SetNodeTestResult(node.NodeId, $"Indexed {count} chunk(s) to {node.VectorBackend}.", false);
            }
            catch (Exception ex)
            {
                SetNodeTestResult(node.NodeId, $"Indexing failed ({ex.GetType().Name}). Check service, file, model and token configuration.", true);
            }
            Render(node);
        }

        private async void TestRagAsync(WorkflowNode node)
        {
            try
            {
                var ret = await WorkflowRunner.ExecuteRagNodeAsync(node, "safety power operation", CancellationToken.None);
                if (ret == null || !ret.Supported || ret.Status != KnowledgeRetrievalStatus.Succeeded)
                    SetNodeTestResult(node.NodeId, $"Retrieval did not return evidence ({ret?.Status.ToString() ?? "unavailable"}).", true);
                else
                    SetNodeTestResult(node.NodeId, $"Retrieved {ret.Evidence.Count} chunk(s) using {node.RetrievalMode}.", false);
            }
            catch (Exception ex)
            {
                SetNodeTestResult(node.NodeId, $"Retrieval failed ({ex.GetType().Name}). Check service settings.", true);
            }
            Render(node);
        }

        private void RenderSceneContextInspector(WorkflowNode node)
        {
            AddTextField("Target Object ID (optional)", node.TargetObjectId, v => { node.TargetObjectId = v; _onNodeChanged?.Invoke(node); });
            AddTextField("Scene Scope Filter (optional)", node.SceneScopeFilter, v => { node.SceneScopeFilter = v; _onNodeChanged?.Invoke(node); });

            var pickerLbl = new Label("Drag Scene GameObject to Bind Safe Properties");
            pickerLbl.AddToClassList("xrai-field-label");
            _scroll.Add(pickerLbl);

            var objField = new ObjectField { objectType = typeof(GameObject), value = _pickedContextObject, allowSceneObjects = true };
            objField.RegisterValueChangedCallback(e => { _pickedContextObject = e.newValue as GameObject; Render(node); });
            _scroll.Add(objField);

            if (_pickedContextObject != null)
            {
                var observer = _pickedContextObject.GetComponent<AiSceneObserverComponent>();
                var ensureBtn = new Button(() =>
                {
                    if (observer == null) observer = Undo.AddComponent<AiSceneObserverComponent>(_pickedContextObject);
                    node.TargetObjectId = observer.ObjectId;
                    _onNodeChanged?.Invoke(node);
                    Render(node);
                }) { text = observer == null ? "Attach AiSceneObserver & Bind" : $"Bound: {observer.ObjectId}" };
                ensureBtn.AddToClassList("xrai-tb-btn");
                ensureBtn.style.marginLeft = 0;
                ensureBtn.style.marginTop = 4;
                _scroll.Add(ensureBtn);

                if (observer != null)
                {
                    foreach (Component comp in _pickedContextObject.GetComponents<Component>())
                    {
                        if (comp == null || comp is AiSceneObserverComponent) continue;
                        foreach (PropertyInfo p in comp.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
                        {
                            if (!p.CanRead || p.GetIndexParameters().Length > 0 || !AiSceneObserverComponent.IsSafeValueType(p.PropertyType)) continue;
                            if (p.Name == "tag" || p.Name == "name" || p.Name == "hideFlags") continue;
                            string label = $"{comp.GetType().Name}.{p.Name}";
                            var addPropBtn = new Button(() =>
                            {
                                Undo.RecordObject(observer, "Add Observed Property");
                                observer.AddPropertyBinding(comp, p.Name, label);
                                SetNodeTestResult(node.NodeId, $"Added '{label}' to {observer.ObjectId}.", false);
                                Render(node);
                            }) { text = $"+ {label}" };
                            addPropBtn.AddToClassList("xrai-tb-btn");
                            addPropBtn.style.marginLeft = 0;
                            addPropBtn.style.marginTop = 2;
                            _scroll.Add(addPropBtn);
                            break; // keep list compact: 1 representative safe property per component
                        }
                    }
                }
            }

            var testBox = new VisualElement();
            testBox.AddToClassList("xrai-section-box");
            var testCtxBtn = new Button(() =>
            {
                var cm = new ContextManager { ScopeKey = node.SceneScopeFilter, SelectedTargetId = node.TargetObjectId };
                XrContextSnapshot snap = cm.CaptureContext(node.SessionId, node.TargetObjectId, "inspector_test");
                SetNodeTestResult(node.NodeId, $"Captured {snap.Properties.Count} property entries for scope '{node.SceneScopeFilter}'.", false);
                Render(node);
            }) { text = "Test Context" };
            testCtxBtn.AddToClassList("xrai-tb-btn-primary");
            testCtxBtn.style.marginLeft = 0;
            testBox.Add(testCtxBtn);
            AddTestStatusLabel(testBox, node.NodeId);
            _scroll.Add(testBox);
        }

        private void RenderMemoryInspector(WorkflowNode node)
        {
            var enToggle = new Toggle("Enable Memory") { value = node.MemoryEnabled, style = { marginTop = 8 } };
            enToggle.RegisterValueChangedCallback(e => { node.MemoryEnabled = e.newValue; _onNodeChanged?.Invoke(node); });
            _scroll.Add(enToggle);

            AddTextField("Session ID", node.SessionId, v => { node.SessionId = v; _onNodeChanged?.Invoke(node); });
            AddIntField("Max Retained Turns", node.MaxRetainedTurns, v => { node.MaxRetainedTurns = Mathf.Clamp(v, 1, 200); _onNodeChanged?.Invoke(node); });

            var persistToggle = new Toggle("Persist to Disk (Opt-in)") { value = node.PersistToDisk, style = { marginTop = 8 } };
            persistToggle.RegisterValueChangedCallback(e => { node.PersistToDisk = e.newValue; _onNodeChanged?.Invoke(node); });
            _scroll.Add(persistToggle);

            var clearBtn = new Button(() =>
            {
                SessionMemoryStore.ClearSession(node.SessionId);
                PersistentMemoryStore.DeleteSession(node.SessionId);
                SetNodeTestResult(node.NodeId, $"Cleared memory for '{node.SessionId}'.", false);
                Render(node);
            }) { text = "Clear Session Memory" };
            clearBtn.AddToClassList("xrai-tb-btn");
            clearBtn.style.marginLeft = 0;
            clearBtn.style.marginTop = 8;
            _scroll.Add(clearBtn);

            int turns = SessionMemoryStore.GetTurns(node.SessionId).Count;
            var countLbl = new Label($"Active turns in '{node.SessionId}': {turns}");
            countLbl.style.fontSize = 11;
            countLbl.style.color = new Color(0.58f, 0.64f, 0.72f);
            countLbl.style.marginTop = 6;
            _scroll.Add(countLbl);
        }

        private void RenderLlmInspector(WorkflowNode node)
        {
            var providers = new List<string> { "ollama", "openai_compatible", "gemini", "claude", "azure_openai", "rest", "mock" };
            int idx = Mathf.Max(0, providers.IndexOf(node.ProviderMode));
            var providerLabel = new Label("Provider");
            providerLabel.AddToClassList("xrai-field-label");
            _scroll.Add(providerLabel);

            var providerDropdown = new PopupField<string>(providers, idx);
            providerDropdown.RegisterValueChangedCallback(e =>
            {
                node.ProviderMode = e.newValue;
                if (e.newValue == "gemini") { node.EndpointUrl = "https://generativelanguage.googleapis.com"; node.BearerEnvVarName = "GEMINI_API_KEY"; node.Model = string.Empty; }
                if (e.newValue == "claude") { node.EndpointUrl = "https://api.anthropic.com"; node.BearerEnvVarName = "ANTHROPIC_API_KEY"; node.Model = string.Empty; }
                if (e.newValue == "azure_openai") { node.EndpointUrl = string.Empty; node.BearerEnvVarName = "AZURE_OPENAI_API_KEY"; node.Model = string.Empty; }
                if (e.newValue == "ollama" && string.IsNullOrWhiteSpace(node.EndpointUrl))
                    node.EndpointUrl = "http://127.0.0.1:11434";
                _onNodeChanged?.Invoke(node);
                Render(node);
            });
            _scroll.Add(providerDropdown);

            AddTextField("Model", node.Model, v => { node.Model = v; _onNodeChanged?.Invoke(node); });

            if (node.ProviderMode == "ollama" || node.ProviderMode == "openai_compatible" || node.ProviderMode == "gemini" || node.ProviderMode == "claude")
            {
                var discoverBtn = new Button(() => DiscoverModelsAsync(node)) { text = "Discover Models" };
                discoverBtn.AddToClassList("xrai-tb-btn");
                discoverBtn.style.marginLeft = 0;
                discoverBtn.style.marginTop = 4;
                _scroll.Add(discoverBtn);
            }

            AddTextField("Endpoint", node.EndpointUrl, v => { node.EndpointUrl = v; _onNodeChanged?.Invoke(node); });
            if (node.ProviderMode == "azure_openai")
                AddTextField("Azure API Version", node.AzureApiVersion, v => { node.AzureApiVersion = v; _onNodeChanged?.Invoke(node); });

            var tempLabel = new Label($"Temperature ({node.Temperature:F2})");
            tempLabel.AddToClassList("xrai-field-label");
            _scroll.Add(tempLabel);

            var tempSlider = new Slider(0f, 1f) { value = node.Temperature };
            tempSlider.RegisterValueChangedCallback(e =>
            {
                node.Temperature = e.newValue;
                tempLabel.text = $"Temperature ({node.Temperature:F2})";
                _onNodeChanged?.Invoke(node);
            });
            _scroll.Add(tempSlider);

            var routeToggle = new Toggle("Use Shared Provider Router") { value = node.EnableProviderRouting, style = { marginTop = 8 } };
            routeToggle.RegisterValueChangedCallback(e =>
            {
                node.EnableProviderRouting = e.newValue;
                if (e.newValue) node.Streaming = false;
                _onNodeChanged?.Invoke(node);
                Render(node);
            });
            _scroll.Add(routeToggle);
            if (node.EnableProviderRouting)
            {
                var objective = new EnumField("Routing Objective", node.RoutingObjective);
                objective.RegisterValueChangedCallback(e =>
                {
                    if (e.newValue is LlmRoutingObjective value) node.RoutingObjective = value;
                    _onNodeChanged?.Invoke(node);
                });
                _scroll.Add(objective);
                AddTextField("Routing Task Type", node.RoutingTaskType, v => { node.RoutingTaskType = v; _onNodeChanged?.Invoke(node); });
                var visionRoute = new Toggle("Require Vision Capability") { value = node.RoutingRequireVision };
                visionRoute.RegisterValueChangedCallback(e => { node.RoutingRequireVision = e.newValue; _onNodeChanged?.Invoke(node); });
                _scroll.Add(visionRoute);
                var toolRoute = new Toggle("Require Tool Calling Capability") { value = node.RoutingRequireToolCalling };
                toolRoute.RegisterValueChangedCallback(e => { node.RoutingRequireToolCalling = e.newValue; _onNodeChanged?.Invoke(node); });
                _scroll.Add(toolRoute);
                AddTextField("Minimum Quality (0-5)", node.RoutingMinimumQuality.ToString("F1"), v => { if (float.TryParse(v, out float score)) { node.RoutingMinimumQuality = Mathf.Clamp(score, 0, 5); _onNodeChanged?.Invoke(node); } });
                AddTextField("Maximum Cost / 1K Tokens", node.RoutingMaximumCostPer1KTokens.ToString("F2"), v => { if (float.TryParse(v, out float cost)) { node.RoutingMaximumCostPer1KTokens = Mathf.Max(0, cost); _onNodeChanged?.Invoke(node); } });
                AddTextField("Maximum Latency (ms)", node.RoutingMaximumLatencyMs >= float.MaxValue ? "Unlimited" : node.RoutingMaximumLatencyMs.ToString("F0"), v => { if (float.TryParse(v, out float latency)) { node.RoutingMaximumLatencyMs = Mathf.Max(0, latency); _onNodeChanged?.Invoke(node); } else if (string.Equals(v, "Unlimited", StringComparison.OrdinalIgnoreCase)) { node.RoutingMaximumLatencyMs = float.MaxValue; _onNodeChanged?.Invoke(node); } });
                _scroll.Add(new HelpBox("Provider routes must be registered by the host through WorkflowRunner.GlobalLlmRouter before Play. Routing uses ranked fallback and runs nonstreaming.", HelpBoxMessageType.Info));
            }

            var streamToggle = new Toggle("Streaming") { value = node.Streaming };
            streamToggle.SetEnabled(!node.EnableProviderRouting);
            streamToggle.style.marginTop = 8;
            streamToggle.RegisterValueChangedCallback(e => { node.Streaming = e.newValue; _onNodeChanged?.Invoke(node); });
            _scroll.Add(streamToggle);

            if (_advancedMode)
            {
                AddTextField("Context Window Tokens", node.ContextWindowTokens.ToString(), v => { if (int.TryParse(v, out int cw)) { node.ContextWindowTokens = Mathf.Clamp(cw, 256, 131072); _onNodeChanged?.Invoke(node); } });
                AddIntField("Max Output Tokens", node.MaxTokens, v => { node.MaxTokens = Mathf.Clamp(v, 32, 16384); _onNodeChanged?.Invoke(node); });
                AddTextField("Top P (0-1)", node.TopP.ToString("F2"), v => { if (float.TryParse(v, out float tp)) { node.TopP = Mathf.Clamp01(tp); _onNodeChanged?.Invoke(node); } });
                AddIntField("Top K", node.LlmTopK, v => { node.LlmTopK = Mathf.Clamp(v, 1, 200); _onNodeChanged?.Invoke(node); });
                AddIntField("Seed (-1 = random)", node.Seed, v => { node.Seed = v; _onNodeChanged?.Invoke(node); });
                AddTextField("Timeout (sec)", node.TimeoutSeconds.ToString("F0"), v => { if (float.TryParse(v, out float sec)) { node.TimeoutSeconds = Mathf.Clamp(sec, 2f, 300f); _onNodeChanged?.Invoke(node); } });
                AddTextField("Bearer Env Var", node.BearerEnvVarName, v => { node.BearerEnvVarName = v; _onNodeChanged?.Invoke(node); });
                var jsonToggle = new Toggle("Structured JSON Output") { value = node.StructuredJsonOutput, style = { marginTop = 6 } };
                jsonToggle.RegisterValueChangedCallback(e => { node.StructuredJsonOutput = e.newValue; _onNodeChanged?.Invoke(node); });
                _scroll.Add(jsonToggle);
                var thinkToggle = new Toggle("Disable Reasoning (<think>)") { value = node.DisableReasoning, style = { marginTop = 6 } };
                thinkToggle.RegisterValueChangedCallback(e => { node.DisableReasoning = e.newValue; _onNodeChanged?.Invoke(node); });
                _scroll.Add(thinkToggle);
            }

            if (node.ProviderMode == "ollama" || node.ProviderMode == "openai_compatible")
            {
                var nativeTools = new Toggle("Native tools (bounded, nonstreaming)") { value = node.NativeToolCallingEnabled };
                nativeTools.RegisterValueChangedCallback(e => { node.NativeToolCallingEnabled = e.newValue; if (e.newValue) node.Streaming = false; _onNodeChanged?.Invoke(node); Render(node); });
                _scroll.Add(nativeTools);
                if (node.NativeToolCallingEnabled)
                {
                    AddTextField("Advertised tool IDs (comma separated)", string.Join(",", node.NativeToolIds ?? Array.Empty<string>()), v => { node.NativeToolIds = v.Split(',').Select(id => id.Trim()).Where(id => id.Length > 0).ToArray(); _onNodeChanged?.Invoke(node); });
                    AddIntField("Maximum model rounds", node.NativeToolMaxModelRounds, v => { node.NativeToolMaxModelRounds = Mathf.Clamp(v, 1, 64); _onNodeChanged?.Invoke(node); });
                    AddIntField("Maximum tool calls", node.NativeToolMaxCalls, v => { node.NativeToolMaxCalls = Mathf.Clamp(v, 1, 256); _onNodeChanged?.Invoke(node); });
                    AddIntField("Tool timeout (seconds)", node.NativeToolTimeoutSeconds, v => { node.NativeToolTimeoutSeconds = Mathf.Clamp(v, 1, 3600); _onNodeChanged?.Invoke(node); });
                    _scroll.Add(new HelpBox("Register schemas and allowlist tools in the host registry. Human confirmation requires the trusted host ToolApprovalHandler callback for each call; this toggle grants no permissions.", HelpBoxMessageType.Info));
                }
            }

            var testBox = new VisualElement();
            testBox.AddToClassList("xrai-section-box");
            var testBtn = new Button(() => TestLlmNodeAsync(node)) { text = "Test Component" };
            testBtn.AddToClassList("xrai-tb-btn-primary");
            testBtn.style.marginLeft = 0;
            testBox.Add(testBtn);
            AddTestStatusLabel(testBox, node.NodeId);
            _scroll.Add(testBox);
        }

        private void AddTestStatusLabel(VisualElement parent, string nodeId = "")
        {
            var (txt, isErr) = GetNodeTestResult(nodeId);
            var testStatus = new Label(txt);
            testStatus.style.marginTop = 6;
            testStatus.style.fontSize = 11;
            testStatus.style.whiteSpace = WhiteSpace.Normal;
            testStatus.style.color = isErr ? XraiEditorTheme.Current.Error : XraiEditorTheme.Current.SecondaryText;
            parent.Add(testStatus);
        }

        private async void DiscoverModelsAsync(WorkflowNode node)
        {
            SetNodeTestResult(node.NodeId, "Discovering models...", false);
            Render(node);

            IAiAssistantProvider provider = WorkflowRunner.CreateProvider(node);
            if (provider is ILlmModelDiscoveryProvider disc)
            {
                LlmModelDiscoveryResult res = await disc.DiscoverModelsAsync(CancellationToken.None);
                if (res.Success && res.Models.Count > 0)
                {
                    node.Model = res.Models[0];
                    SetNodeTestResult(node.NodeId, $"Discovered {res.Models.Count} model(s): {string.Join(", ", res.Models)}", false);
                    _onNodeChanged?.Invoke(node);
                }
                else
                {
                    SetNodeTestResult(node.NodeId, $"Discovery failed: {res.ErrorMessage}", true);
                }
                var latest = GetNodeTestResult(node.NodeId);
                ToolkitDiagnosticRegistry.RecordEvent("ComponentInspector", latest.Text);
                _onStatus?.Invoke(latest.Text);
                Render(node);
            }
        }

        private async void TestLlmNodeAsync(WorkflowNode node)
        {
            SetNodeTestResult(node.NodeId, $"Testing {node.ProviderMode} ({node.Model})...", false);
            Render(node);

            IAiAssistantProvider provider = WorkflowRunner.CreateProvider(node);
            if (provider == null)
            {
                SetNodeTestResult(node.NodeId, $"Unsupported provider '{node.ProviderMode}'.", true);
                Render(node);
                return;
            }
            var req = new AiQueryRequest { SessionId = node.SessionId, Question = "Reply with OK and your model readiness." };
            AiQueryResponse resp = await provider.QueryAsync(req, CancellationToken.None);

            if (resp != null && resp.Status == AiRequestStatus.Succeeded)
            {
                SetNodeTestResult(node.NodeId, $"OK ({resp.LatencyMs:F0} ms): {ThinkingTagStreamFilter.Strip(resp.Answer)}", false);
            }
            else
            {
                SetNodeTestResult(node.NodeId, $"Failed: {resp?.Error?.Message ?? "Unknown error"}", true);
            }
            var latest = GetNodeTestResult(node.NodeId);
            ToolkitDiagnosticRegistry.RecordEvent("ComponentInspector", latest.Text);
            _onStatus?.Invoke(latest.Text);
            Render(node);
        }

        private void AddTextField(string label, string value, Action<string> onChange, bool multiline = false)
            => AddTextFieldTo(_scroll, label, value, onChange, multiline);

        private void AddTextFieldTo(VisualElement parent, string label, string value, Action<string> onChange, bool multiline = false)
        {
            var lbl = new Label(label);
            lbl.AddToClassList("xrai-field-label");
            parent.Add(lbl);

            var tf = new TextField { value = value ?? string.Empty, multiline = multiline };
            tf.AddToClassList("xrai-input");
            if (multiline) tf.style.minHeight = 64;
            tf.RegisterValueChangedCallback(e => onChange?.Invoke(e.newValue));
            parent.Add(tf);
        }

        private void AddIntField(string label, int value, Action<int> onChange)
            => AddIntFieldTo(_scroll, label, value, onChange);

        private void AddIntFieldTo(VisualElement parent, string label, int value, Action<int> onChange)
        {
            var lbl = new Label(label);
            lbl.AddToClassList("xrai-field-label");
            parent.Add(lbl);

            var nf = new IntegerField { value = value };
            nf.AddToClassList("xrai-input");
            nf.RegisterValueChangedCallback(e => onChange?.Invoke(e.newValue));
            parent.Add(nf);
        }
    }
}
