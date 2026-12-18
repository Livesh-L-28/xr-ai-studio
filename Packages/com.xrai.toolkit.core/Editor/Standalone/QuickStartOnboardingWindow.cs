using System;
using System.Collections.Generic;
using System.Threading;
using UnityEditor;
using UnityEngine;
using XRAI.Toolkit.Components;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Providers;

namespace XRAI.Toolkit.Standalone.Editor
{
    public enum UniversalTemplateKind
    {
        GeneralAiChatbot,
        DocumentAssistant,
        IntelligentNpc,
        AiTutor,
        EquipmentTraining,
        MaintenanceAssistant,
        ArObjectAssistant,
        VirtualMuseumGuide,
        VoiceAssistant,
        ProductShowcase
    }

    public sealed class UniversalTemplatePreset
    {
        public UniversalTemplateKind Kind;
        public string DisplayName;
        public string SystemPrompt;
        public bool RequiresKnowledge;
        public bool RequiresNpc;
        public bool RequiresObserver;
    }

    /// <summary>
    /// One-Click Quick Start Onboarding window (works in both Standalone Unity and VR Builder projects).
    /// Enables configuration, model discovery, sample generation, and first live inference in under 5 user actions.
    /// </summary>
    public class QuickStartOnboardingWindow : EditorWindow
    {
        private static readonly UniversalTemplatePreset[] Presets =
        {
            new UniversalTemplatePreset { Kind = UniversalTemplateKind.GeneralAiChatbot, DisplayName = "1. General AI Chatbot", SystemPrompt = "You are a helpful, concise AI assistant." },
            new UniversalTemplatePreset { Kind = UniversalTemplateKind.DocumentAssistant, DisplayName = "2. Document Assistant", SystemPrompt = "Answer strictly using provided manual excerpts.", RequiresKnowledge = true },
            new UniversalTemplatePreset { Kind = UniversalTemplateKind.IntelligentNpc, DisplayName = "3. Intelligent NPC", SystemPrompt = "You are an interactive character guide.", RequiresNpc = true },
            new UniversalTemplatePreset { Kind = UniversalTemplateKind.AiTutor, DisplayName = "4. AI Tutor", SystemPrompt = "Guide the learner step-by-step and check understanding." },
            new UniversalTemplatePreset { Kind = UniversalTemplateKind.EquipmentTraining, DisplayName = "5. Equipment Training", SystemPrompt = "Prioritize safety interlocks before power operations.", RequiresKnowledge = true, RequiresObserver = true },
            new UniversalTemplatePreset { Kind = UniversalTemplateKind.MaintenanceAssistant, DisplayName = "6. Maintenance Assistant", SystemPrompt = "Provide maintenance steps with safety citations.", RequiresKnowledge = true, RequiresObserver = true },
            new UniversalTemplatePreset { Kind = UniversalTemplateKind.ArObjectAssistant, DisplayName = "7. AR Object Assistant", SystemPrompt = "Describe the selected object clearly.", RequiresObserver = true },
            new UniversalTemplatePreset { Kind = UniversalTemplateKind.VirtualMuseumGuide, DisplayName = "8. Virtual Museum Guide", SystemPrompt = "Share engaging historical context for visitors.", RequiresNpc = true },
            new UniversalTemplatePreset { Kind = UniversalTemplateKind.VoiceAssistant, DisplayName = "9. Voice Assistant (TTS Output)", SystemPrompt = "Keep responses short and natural for speech output." },
            new UniversalTemplatePreset { Kind = UniversalTemplateKind.ProductShowcase, DisplayName = "10. Product Showcase", SystemPrompt = "Highlight product features accurately.", RequiresObserver = true }
        };

        private int _selectedTemplateIdx = 0;
        private LlmProviderKind _providerKind = LlmProviderKind.Ollama;
        private string _endpointUrl = "http://127.0.0.1:11434";
        private string _model = "qwen3:4b";
        private string _status = "Ready. Action 1: Choose Template & Provider -> Action 2: Check/Discover -> Action 3: Create & Test.";
        private string _lastAnswer = string.Empty;

        [MenuItem("Tools/XR AI Toolkit/Quick Start Onboarding")]
        public static void ShowWindow()
        {
            GetWindow<QuickStartOnboardingWindow>("XR AI Quick Start").minSize = new Vector2(540f, 440f);
        }

        public static IReadOnlyList<UniversalTemplatePreset> GetTemplates() => Presets;

        public static GameObject InstantiateTemplateInScene(UniversalTemplateKind kind, LlmProviderKind providerKind, string endpointUrl, string model)
        {
            UniversalTemplatePreset preset = Presets[(int)kind];
            var go = new GameObject($"XRAI_{kind}");
            AiAssistantComponent assistant = go.AddComponent<AiAssistantComponent>();
            assistant.ConfigureProvider(providerKind, endpointUrl, model, preset.SystemPrompt);
            go.AddComponent<AiMemoryComponent>();
            if (preset.RequiresKnowledge) go.AddComponent<AiKnowledgeAssistantComponent>();
            if (preset.RequiresObserver) go.AddComponent<AiSceneObserverComponent>();
            if (preset.RequiresNpc) go.AddComponent<AiNpcControllerComponent>();
            return go;
        }

        private void OnGUI()
        {
            EditorGUILayout.LabelField("XR AI Toolkit — One-Click Quick Start", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox($"Unity {Application.unityVersion} | Standalone Runtime Ready | VR Builder Optional", MessageType.Info);

            string[] names = Array.ConvertAll(Presets, p => p.DisplayName);
            _selectedTemplateIdx = EditorGUILayout.Popup("Template", _selectedTemplateIdx, names);
            _providerKind = (LlmProviderKind)EditorGUILayout.EnumPopup("Provider", _providerKind);
            if (_providerKind != LlmProviderKind.Mock)
            {
                _endpointUrl = EditorGUILayout.TextField("Endpoint URL", _endpointUrl);
                _model = EditorGUILayout.TextField("Model", _model);
            }

            EditorGUILayout.Space(6);
            if (GUILayout.Button("1. Discover Models (Ollama / OpenAI-Compatible)"))
            {
                DiscoverAsync();
            }
            if (GUILayout.Button("2. Create Scene Object & Generate UI Prefabs"))
            {
                InstantiateTemplateInScene(Presets[_selectedTemplateIdx].Kind, _providerKind, _endpointUrl, _model);
                UiPrefabAndSampleGenerator.GenerateAllPrefabs();
                _status = $"Created '{Presets[_selectedTemplateIdx].DisplayName}' in scene + 8 UI prefabs.";
            }
            if (GUILayout.Button("3. Run First Live Inference Test"))
            {
                RunTestInferenceAsync();
            }

            EditorGUILayout.Space(6);
            EditorGUILayout.HelpBox(_status, MessageType.None);
            if (!string.IsNullOrEmpty(_lastAnswer))
            {
                EditorGUILayout.LabelField("Live Response:", EditorStyles.boldLabel);
                EditorGUILayout.TextArea(_lastAnswer, GUILayout.Height(80));
            }
        }

        private async void DiscoverAsync()
        {
            var opts = new LlmGenerationOptions { EndpointUrl = _endpointUrl, TimeoutSeconds = 10f };
            LlmModelDiscoveryResult res = await new OllamaLlmProvider(opts).DiscoverModelsAsync();
            _status = res.Success && res.Models.Count > 0
                ? $"Discovered {res.Models.Count} model(s): {string.Join(", ", res.Models)}"
                : $"Discovery failed: {res.ErrorMessage}";
            if (res.Success && res.Models.Count > 0) _model = res.Models[0];
            Repaint();
        }

        private async void RunTestInferenceAsync()
        {
            UniversalTemplatePreset preset = Presets[_selectedTemplateIdx];
            var opts = new LlmGenerationOptions { ProviderKind = _providerKind, EndpointUrl = _endpointUrl, Model = _model, SystemPrompt = preset.SystemPrompt };
            IAiAssistantProvider prov = _providerKind == LlmProviderKind.Ollama
                ? (IAiAssistantProvider)new OllamaLlmProvider(opts)
                : new MockAiAssistantProvider();
            AiQueryResponse resp = await prov.QueryAsync(new AiQueryRequest { Question = "Confirm readiness in one short sentence." }, CancellationToken.None);
            _status = $"Status={resp.Status} | Origin={resp.ResponseOrigin} | Latency={resp.LatencyMs:F1}ms";
            _lastAnswer = resp.Answer ?? resp.Error?.Message ?? string.Empty;
            Repaint();
        }
    }
}
