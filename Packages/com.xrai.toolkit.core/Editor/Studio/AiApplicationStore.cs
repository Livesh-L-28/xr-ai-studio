using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.SceneManagement;
using XRAI.Toolkit.Runtime;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Providers;

namespace XRAI.Toolkit.Studio.Editor
{
    public enum ApplicationTemplateKind
    {
        AiChatbot,
        DocumentAssistant,
        ContextAwareAssistant,
        IntelligentNpc,
        VoiceAssistant,
        VrTrainingAssistant
    }

    public enum MemoryModeKind
    {
        None,
        Conversation,
        PersistentOptIn
    }

    public enum CreationModeKind
    {
        QuickDemo,
        UseMyScene,
        AdvancedSetup
    }

    public enum ApplicationReadinessStatus
    {
        SetupIncomplete,
        ReadyToConfigure,
        ProviderVerified,
        FunctionalTestPassed,
        Generated,
        RuntimeVerified,
        Failed,
        RetestRequired
    }

    public enum VerificationLevelStatus
    {
        NotConfigured,
        Configured,
        Testing,
        Passed,
        Failed,
        Blocked,
        NotTested,
        StaleRetestRequired
    }

    [Serializable]
    public sealed class VrTrainingStepSpec
    {
        public string StepId = "step-" + Guid.NewGuid().ToString("N").Substring(0, 6);
        public string StepTitle = "Training Step";
        public string Instructions = "Follow the guided instruction and perform the approved interaction.";
        public string TargetObjectName = string.Empty;
        public string ApprovedInteractionId = string.Empty;
        public string PreconditionKey = string.Empty;
        public string PreconditionValue = string.Empty;
        public string ExpectedObservedKey = string.Empty;
        public string ExpectedObservedValue = string.Empty;
        public string ClarificationPrompt = "Could you clarify which component you are interacting with?";
        public string FailureFallback = "Block completion and prompt trainee to verify preconditions.";
    }

    [Serializable]
    public sealed class ApplicationVerificationState
    {
        public VerificationLevelStatus Level1Config = VerificationLevelStatus.NotConfigured;
        public VerificationLevelStatus Level2Provider = VerificationLevelStatus.NotTested;
        public VerificationLevelStatus Level3Functional = VerificationLevelStatus.NotTested;
        public VerificationLevelStatus Level4UnityWiring = VerificationLevelStatus.NotTested;
        public VerificationLevelStatus Level5Runtime = VerificationLevelStatus.NotTested;
        public string LastSummary = "Not verified yet.";
        public string LastVerifiedUtc = string.Empty;
        public double LastLatencyMs;

        public void MarkStale()
        {
            if (Level2Provider == VerificationLevelStatus.Passed) Level2Provider = VerificationLevelStatus.StaleRetestRequired;
            if (Level3Functional == VerificationLevelStatus.Passed) Level3Functional = VerificationLevelStatus.StaleRetestRequired;
            if (Level4UnityWiring == VerificationLevelStatus.Passed) Level4UnityWiring = VerificationLevelStatus.StaleRetestRequired;
            if (Level5Runtime == VerificationLevelStatus.Passed) Level5Runtime = VerificationLevelStatus.StaleRetestRequired;
            LastSummary = "Configuration changed — retest required.";
        }
    }

    /// <summary>
    /// Portable, self-contained AI Application Definition with reusable profile IDs,
    /// creation mode, 5-level verification state, and visual VR training steps.
    /// </summary>
    [Serializable]
    public sealed class AiApplicationDefinition
    {
        public string ApplicationId = "app-" + Guid.NewGuid().ToString("N").Substring(0, 8);
        public string Name = "AI Chat Assistant";
        public ApplicationTemplateKind Template = ApplicationTemplateKind.AiChatbot;
        public CreationModeKind CreationMode = CreationModeKind.QuickDemo;
        public ApplicationReadinessStatus Readiness = ApplicationReadinessStatus.ReadyToConfigure;
        public ApplicationVerificationState Verification = new ApplicationVerificationState();

        // Reusable Resource Profile IDs (Stage 17.3)
        public string ModelProfileId = "mdl-ollama-default";
        public string KnowledgeProfileId = "kbp-default";
        public string VoiceProfileId = "vox-default";
        public string MemoryProfileId = "mem-default";
        public string EvaluationProfileId = "evp-default";

        // Provider & Model snapshot
        public LlmProviderKind ProviderKind = LlmProviderKind.Ollama;
        public string EndpointUrl = "http://127.0.0.1:11434";
        public string Model = "qwen3:4b";
        public string SystemPrompt = "You are a helpful, concise XR AI assistant.";
        public float Temperature = 0.2f;
        public int MaxTokens = 512;
        public float TimeoutSeconds = 30f;
        public string AzureApiVersion = "2024-10-21";
        public string BearerEnvVarName = "XRAI_AI_BEARER_TOKEN";

        // B. Document Assistant
        public bool EnableKnowledge = false;
        public string KnowledgeBaseId = string.Empty;
        public string RetrievalMode = "Keyword Search"; // Keyword Search | Semantic Search | Existing RAG Backend
        public List<string> IngestedDocumentPaths = new List<string>();
        public int IndexedChunkCount = 0;

        // C. Context-Aware Assistant
        public bool EnableSceneAwareness = false;
        public string ContextTargetObjectName = string.Empty;
        public List<string> ApprovedContextObjectIds = new List<string>();
        public List<string> ApprovedPropertyBindings = new List<string>();

        // D. Intelligent NPC
        public string NpcName = "Guide NPC";
        public string NpcPersonality = "You are a helpful, friendly virtual guide. Keep answers concise.";
        public string NpcTargetObjectName = string.Empty;
        public string NpcAnimatorTrigger = "Talk";

        // E. Voice Assistant
        public bool EnableVoiceOutput = false;
        public VoiceCapabilityMode VoiceMode = VoiceCapabilityMode.FullVoiceConversation;
        public string VoiceLanguage = "en";
        public string SelectedMicrophone = string.Empty;
        public string SttEndpointUrl = string.Empty;
        public string TtsEndpointUrl = string.Empty;

        // Memory & Vision
        public MemoryModeKind MemoryMode = MemoryModeKind.Conversation;
        public int MaxMemoryTurns = 10;
        public bool EnableVision = false;

        // F. VR Training & Guardrails (deny unregistered actions by default; NO sample equipment defaults!)
        public bool DenyUnregisteredActions = true;
        public List<string> AllowedActions = new List<string>();
        public List<string> AllowedTargetObjects = new List<string>();
        public string TrainingProcedureName = "XRAI_Training_Process";
        public string ExpectedObservedStateKey = string.Empty;
        public string ExpectedObservedStateValue = string.Empty;
        public List<VrTrainingStepSpec> TrainingSteps = new List<VrTrainingStepSpec>();

        // Scene & Isolation
        public string SessionId = "sess-" + Guid.NewGuid().ToString("N").Substring(0, 8);
        public string AssociatedScenePath = string.Empty;
        public string BoundGameObjectName = string.Empty;
        public string OutputUiPrefabName = "AI_Chat_Panel.prefab";
        public string CreatedAtUtc = DateTime.UtcNow.ToString("O");
    }

    [Serializable]
    public sealed class AiApplicationBundle
    {
        public string SchemaVersion = "1.2";
        public bool FirstTimeSetupCompleted = false;
        public List<AiApplicationDefinition> Applications = new List<AiApplicationDefinition>();
    }

    public static class AiApplicationStore
    {
        public const string DefaultPath = "ProjectSettings/XRAI_Applications.json";

        public static Func<AiApplicationDefinition, string> VrBuilderProcessGeneratorHook;

        public static AiApplicationBundle Load(string path = DefaultPath)
        {
            if (File.Exists(path))
            {
                try
                {
                    var loaded = JsonConvert.DeserializeObject<AiApplicationBundle>(File.ReadAllText(path));
                    if (loaded != null)
                    {
                        loaded.Applications ??= new List<AiApplicationDefinition>();
                        foreach (var a in loaded.Applications) a.Verification ??= new ApplicationVerificationState();
                        return loaded;
                    }
                }
                catch { }
            }
            return new AiApplicationBundle();
        }

        public static void Save(AiApplicationBundle bundle, string path = DefaultPath)
        {
            if (bundle == null) throw new ArgumentNullException(nameof(bundle));
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(path, JsonConvert.SerializeObject(bundle, Formatting.Indented));
        }

        public static string GenerateUniqueAppName(AiApplicationBundle bundle, string baseName)
        {
            string clean = string.IsNullOrWhiteSpace(baseName) ? "AI Application" : baseName.Trim();
            if (bundle?.Applications == null || !bundle.Applications.Any(a => string.Equals(a.Name, clean, StringComparison.OrdinalIgnoreCase)))
                return clean;

            int idx = 2;
            while (bundle.Applications.Any(a => string.Equals(a.Name, $"{clean} {idx}", StringComparison.OrdinalIgnoreCase)))
                idx++;
            return $"{clean} {idx}";
        }

        public static AiApplicationDefinition CreateFromTemplate(ApplicationTemplateKind kind, string name = null, AiApplicationBundle existingBundle = null)
        {
            SharedAiDefaults defaults = ProjectDoctorService.LoadSharedDefaults();
            CoreResourceProfileBundle profiles = CoreResourceProfileStore.Load();
            ModelResourceProfile defModel = profiles.Models.FirstOrDefault(m => m.IsDefault) ?? profiles.Models[0];

            string baseName = string.IsNullOrWhiteSpace(name) ? GetDefaultName(kind) : name.Trim();
            string uniqueName = existingBundle != null ? GenerateUniqueAppName(existingBundle, baseName) : baseName;

            var app = new AiApplicationDefinition
            {
                Template = kind,
                Name = uniqueName,
                ModelProfileId = defModel.ProfileId,
                ProviderKind = defModel.ProviderKind,
                EndpointUrl = defModel.EndpointUrl,
                Model = defModel.ProviderKind == LlmProviderKind.Mock ? "mock" : defModel.Model,
                BearerEnvVarName = defModel.BearerEnvVarName,
                Temperature = defModel.Temperature,
                MaxTokens = defModel.MaxTokens,
                TimeoutSeconds = defModel.TimeoutSeconds,
                AssociatedScenePath = SceneManager.GetActiveScene().path,
                DenyUnregisteredActions = true
            };

            switch (kind)
            {
                case ApplicationTemplateKind.AiChatbot:
                    app.OutputUiPrefabName = "AI_Chat_Panel.prefab";
                    app.MemoryMode = MemoryModeKind.Conversation;
                    break;
                case ApplicationTemplateKind.DocumentAssistant:
                    app.EnableKnowledge = true;
                    app.KnowledgeBaseId = "kb-" + Guid.NewGuid().ToString("N").Substring(0, 6);
                    app.SystemPrompt = "Answer strictly using the retrieved document evidence and cite your sources.";
                    app.OutputUiPrefabName = "Citation_Viewer.prefab";
                    break;
                case ApplicationTemplateKind.ContextAwareAssistant:
                    app.EnableSceneAwareness = true;
                    app.SystemPrompt = "Use the observed Unity scene object properties to give accurate context-aware answers.";
                    app.OutputUiPrefabName = "Object_Information_Panel.prefab";
                    break;
                case ApplicationTemplateKind.IntelligentNpc:
                    app.MemoryMode = MemoryModeKind.Conversation;
                    app.SystemPrompt = "Role: Guide NPC. You are a helpful, friendly virtual guide.";
                    app.OutputUiPrefabName = "NPC_Dialogue_Panel.prefab";
                    break;
                case ApplicationTemplateKind.VoiceAssistant:
                    app.EnableVoiceOutput = true;
                    app.SystemPrompt = "Provide concise spoken responses suitable for text-to-speech playback.";
                    app.OutputUiPrefabName = "Voice_Interaction_Panel.prefab";
                    if (Microphone.devices != null && Microphone.devices.Length > 0)
                        app.SelectedMicrophone = Microphone.devices[0];
                    break;
                case ApplicationTemplateKind.VrTrainingAssistant:
                    app.EnableKnowledge = true;
                    app.EnableSceneAwareness = true;
                    app.KnowledgeBaseId = "kb-training-" + Guid.NewGuid().ToString("N").Substring(0, 4);
                    app.SystemPrompt = "Guide the trainee step-by-step and validate observed physical states before advancing.";
                    app.OutputUiPrefabName = "Training_HUD.prefab";
                    break;
            }
            return app;
        }

        public static bool ValidateTemplateReadiness(AiApplicationDefinition app, out List<string> missingRequirements)
        {
            missingRequirements = new List<string>();
            if (app == null) { missingRequirements.Add("Application definition is null."); return false; }
            if (string.IsNullOrWhiteSpace(app.Name)) missingRequirements.Add("Application Name is required.");
            if (app.ProviderKind != LlmProviderKind.Mock && string.IsNullOrWhiteSpace(app.Model))
                missingRequirements.Add("AI Model identifier is required.");

            switch (app.Template)
            {
                case ApplicationTemplateKind.AiChatbot:
                    if (string.IsNullOrWhiteSpace(app.SystemPrompt))
                        missingRequirements.Add("Assistant Instructions are required.");
                    break;
                case ApplicationTemplateKind.DocumentAssistant:
                    if (app.IndexedChunkCount <= 0 && app.RetrievalMode == "Keyword Search")
                        missingRequirements.Add("Ingest at least one document (.txt, .md, .csv, or uncompressed .pdf).");
                    break;
                case ApplicationTemplateKind.ContextAwareAssistant:
                    if (app.ApprovedContextObjectIds == null || app.ApprovedContextObjectIds.Count == 0)
                        missingRequirements.Add("Bind and approve at least one Unity GameObject for Scene Context.");
                    break;
                case ApplicationTemplateKind.IntelligentNpc:
                    if (string.IsNullOrWhiteSpace(app.NpcName) || string.IsNullOrWhiteSpace(app.NpcPersonality))
                        missingRequirements.Add("NPC Name and Personality are required.");
                    break;
                case ApplicationTemplateKind.VoiceAssistant:
                    if (string.IsNullOrWhiteSpace(app.SttEndpointUrl) && string.IsNullOrWhiteSpace(app.TtsEndpointUrl))
                        missingRequirements.Add("Configure at least an STT or TTS endpoint URL.");
                    break;
                case ApplicationTemplateKind.VrTrainingAssistant:
#if !VR_BUILDER_PRESENT
                    missingRequirements.Add("VR Builder 5.9.0 is not installed in this project.");
#endif
                    if (app.TrainingSteps == null || app.TrainingSteps.Count == 0)
                    {
                        if (app.AllowedActions == null || app.AllowedActions.Count == 0)
                            missingRequirements.Add("Add at least one training step with an approved interaction.");
                        if (string.IsNullOrWhiteSpace(app.ExpectedObservedStateKey))
                            missingRequirements.Add("Configure expected observed state for procedural verification.");
                    }
                    break;
            }

            app.Verification ??= new ApplicationVerificationState();
            app.Verification.Level1Config = missingRequirements.Count == 0 ? VerificationLevelStatus.Configured : VerificationLevelStatus.NotConfigured;
            if (missingRequirements.Count > 0 && app.Readiness != ApplicationReadinessStatus.Failed)
                app.Readiness = ApplicationReadinessStatus.SetupIncomplete;
            else if (missingRequirements.Count == 0 && app.Readiness == ApplicationReadinessStatus.SetupIncomplete)
                app.Readiness = ApplicationReadinessStatus.ReadyToConfigure;

            return missingRequirements.Count == 0;
        }

        public static string GetDefaultName(ApplicationTemplateKind kind)
        {
            return kind switch
            {
                ApplicationTemplateKind.AiChatbot => "AI Chat Assistant",
                ApplicationTemplateKind.DocumentAssistant => "Document Knowledge Assistant",
                ApplicationTemplateKind.ContextAwareAssistant => "Context-Aware Scene Assistant",
                ApplicationTemplateKind.IntelligentNpc => "Intelligent NPC Guide",
                ApplicationTemplateKind.VoiceAssistant => "Voice Assistant",
                ApplicationTemplateKind.VrTrainingAssistant => "VR Training Assistant",
                _ => "Custom AI Application"
            };
        }

        public static AiApplicationDefinition Duplicate(AiApplicationBundle bundle, AiApplicationDefinition src)
        {
            var copy = JsonConvert.DeserializeObject<AiApplicationDefinition>(JsonConvert.SerializeObject(src));
            copy.ApplicationId = "app-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            copy.SessionId = "sess-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            copy.Name = GenerateUniqueAppName(bundle, src.Name);
            copy.BoundGameObjectName = string.Empty;
            copy.Readiness = ApplicationReadinessStatus.ReadyToConfigure;
            copy.Verification = new ApplicationVerificationState();
            bundle.Applications.Add(copy);
            return copy;
        }

        public static IAiAssistantProvider CreateProviderForApp(AiApplicationDefinition app)
        {
            return app.ProviderKind switch
            {
                LlmProviderKind.Mock => new MockAiAssistantProvider(),
                LlmProviderKind.Ollama => new OllamaLlmProvider(new LlmGenerationOptions
                {
                    ProviderKind = LlmProviderKind.Ollama,
                    EndpointUrl = app.EndpointUrl,
                    Model = app.Model,
                    Temperature = app.Temperature,
                    MaxTokens = app.MaxTokens,
                    SystemPrompt = app.SystemPrompt,
                    TimeoutSeconds = app.TimeoutSeconds
                }),
                LlmProviderKind.OpenAiCompatible => new OpenAiCompatibleLlmProvider(new LlmGenerationOptions
                {
                    ProviderKind = LlmProviderKind.OpenAiCompatible,
                    EndpointUrl = app.EndpointUrl,
                    Model = app.Model,
                    Temperature = app.Temperature,
                    MaxTokens = app.MaxTokens,
                    SystemPrompt = app.SystemPrompt,
                    TimeoutSeconds = app.TimeoutSeconds,
                    BearerEnvVarName = app.BearerEnvVarName
                }, new EnvCred(app.BearerEnvVarName)),
                LlmProviderKind.Gemini => new GeminiLlmProvider(CloudOptions(app), new EnvCred(app.BearerEnvVarName)),
                LlmProviderKind.Claude => new ClaudeLlmProvider(CloudOptions(app), new EnvCred(app.BearerEnvVarName)),
                LlmProviderKind.AzureOpenAi => new AzureOpenAiLlmProvider(CloudOptions(app), new EnvCred(app.BearerEnvVarName)),
                LlmProviderKind.GenericRest => new RestAiAssistantProvider(
                    new AiRuntimeConfiguration { EndpointUrl = app.EndpointUrl, TimeoutSeconds = app.TimeoutSeconds, KnowledgeBaseId = app.KnowledgeBaseId },
                    new EnvCred(app.BearerEnvVarName)),
                _ => throw new InvalidOperationException($"Unsupported provider kind: {app.ProviderKind}")
            };
        }

        private static LlmGenerationOptions CloudOptions(AiApplicationDefinition app) => new LlmGenerationOptions
        {
            ProviderKind = app.ProviderKind, EndpointUrl = app.EndpointUrl, Model = app.Model,
            Temperature = app.Temperature, MaxTokens = app.MaxTokens, SystemPrompt = app.SystemPrompt,
            TimeoutSeconds = app.TimeoutSeconds, BearerEnvVarName = app.BearerEnvVarName, AzureApiVersion = app.AzureApiVersion
        };

        private sealed class EnvCred : ICredentialProvider
        {
            private readonly string _var;
            public EnvCred(string varName) => _var = varName;
            public string GetBearerToken() => string.IsNullOrWhiteSpace(_var) ? null : Environment.GetEnvironmentVariable(_var);
        }
    }
}
