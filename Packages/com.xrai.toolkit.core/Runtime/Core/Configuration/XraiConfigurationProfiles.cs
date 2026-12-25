using System;
using System.Collections.Generic;
using UnityEngine;
using XRAI.Toolkit.Runtime.Providers;

namespace XRAI.Toolkit.Runtime.Configuration
{
    public enum DeploymentEnvironmentKind
    {
        EditorLocalhost,
        WindowsLocalhost,
        QuestLocalhost,
        RemoteEndpoint
    }

    public abstract class XraiVersionedProfileAsset : ScriptableObject
    {
        [SerializeField] private int schemaVersion = 1;
        public int SchemaVersion => schemaVersion;
        public virtual void ResetToDefaults() { }
    }

    [CreateAssetMenu(fileName = "LlmProviderProfile", menuName = "XR AI Toolkit/Profiles/LLM Provider Profile")]
    public sealed class LlmProviderProfileAsset : XraiVersionedProfileAsset
    {
        public LlmProviderKind providerKind = LlmProviderKind.Ollama;
        public string endpointUrl = "http://127.0.0.1:11434";
        public string model = "qwen3:4b";
        public string bearerEnvVarName = "XRAI_AI_BEARER_TOKEN";
        [Range(0f, 2f)] public float temperature = 0.2f;
        [Range(0f, 1f)] public float topP = 0.9f;
        public int maxOutputTokens = 512;
        public int contextWindowTokens = 4096;
        public bool streaming = true;
        public float timeoutSeconds = 30f;
        public int maxRetries = 1;
        public string[] stopSequences = Array.Empty<string>();
        public bool structuredJsonOutput = false;
        public bool disableReasoning = true;

        public override void ResetToDefaults()
        {
            providerKind = LlmProviderKind.Ollama;
            endpointUrl = "http://127.0.0.1:11434";
            model = "qwen3:4b";
            bearerEnvVarName = "XRAI_AI_BEARER_TOKEN";
            temperature = 0.2f;
            topP = 0.9f;
            maxOutputTokens = 512;
            contextWindowTokens = 4096;
            streaming = true;
            timeoutSeconds = 30f;
            maxRetries = 1;
            structuredJsonOutput = false;
            disableReasoning = true;
        }
    }

    [CreateAssetMenu(fileName = "EmbeddingProviderProfile", menuName = "XR AI Toolkit/Profiles/Embedding Provider Profile")]
    public sealed class EmbeddingProviderProfileAsset : XraiVersionedProfileAsset
    {
        public string providerType = "ollama"; // ollama | openai_compatible
        public string endpointUrl = "http://127.0.0.1:11434";
        public string model = "all-minilm:22m";
        public int expectedDimensions = 384;
        public int batchSize = 16;
        public float timeoutSeconds = 30f;
        public string bearerEnvVarName = "XRAI_AI_BEARER_TOKEN";
    }

    [CreateAssetMenu(fileName = "KnowledgeBaseProfile", menuName = "XR AI Toolkit/Profiles/Knowledge Base Profile")]
    public sealed class KnowledgeBaseProfileAsset : XraiVersionedProfileAsset
    {
        public string knowledgeBaseId = "kb-default";
        public string retrievalMode = "lexical"; // lexical | semantic | hybrid | external_rag
        public int chunkSizeChars = 400;
        public int chunkOverlapChars = 60;
        public int topK = 4;
        public float minScoreThreshold = 0.0f;
        public int maxEvidenceTokens = 1000;
        public EmbeddingProviderProfileAsset embeddingProfile;
        public string vectorBackend = "faiss";
        public string vectorServiceUrl = string.Empty;
        public string vectorTokenEnvVarName = string.Empty;
    }

    [CreateAssetMenu(fileName = "SceneContextProfile", menuName = "XR AI Toolkit/Profiles/Scene Context Profile")]
    public sealed class SceneContextProfileAsset : XraiVersionedProfileAsset
    {
        public string sceneScopeFilter = string.Empty;
        public int maxProperties = 32;
        public float periodicRefreshSeconds = 0f;
        public bool captureOnRequest = true;
    }

    [CreateAssetMenu(fileName = "MemoryProfile", menuName = "XR AI Toolkit/Profiles/Memory Profile")]
    public sealed class MemoryProfileAsset : XraiVersionedProfileAsset
    {
        public bool enabled = true;
        public string sessionId = "sess-default";
        public int maxTurns = 10;
        public int historyTokenBudget = 1200;
        public bool persistToDisk = false;
        public bool redactSensitiveData = true;
    }

    [CreateAssetMenu(fileName = "SystemPromptTemplate", menuName = "XR AI Toolkit/Profiles/System Prompt Template")]
    public sealed class SystemPromptTemplateAsset : XraiVersionedProfileAsset
    {
        public string assistantRole = "XR AI Assistant";
        [TextArea(2, 6)] public string instructions = "You are a concise, safety-focused XR AI assistant.";
        public string responseLanguage = "English";
        public string responseStyle = "Concise and grounded";
        [TextArea(3, 8)] public string template = "Role: {role}\nLanguage: {language}\nStyle: {style}\nInstructions: {instructions}";
    }

    [CreateAssetMenu(fileName = "SttProviderProfile", menuName = "XR AI Toolkit/Profiles/STT Provider Profile")]
    public sealed class SttProviderProfileAsset : XraiVersionedProfileAsset
    {
        public string endpointUrl = "http://127.0.0.1:8000/stt";
        public string model = "faster-whisper";
        public string language = "en";
        public float timeoutSeconds = 15f;
        public string bearerEnvVarName = "XRAI_AI_BEARER_TOKEN";
    }

    [CreateAssetMenu(fileName = "TtsProviderProfile", menuName = "XR AI Toolkit/Profiles/TTS Provider Profile")]
    public sealed class TtsProviderProfileAsset : XraiVersionedProfileAsset
    {
        public string endpointUrl = "http://127.0.0.1:8000/tts";
        public string voiceId = "default";
        public string language = "en";
        [Range(0.5f, 2f)] public float speechRate = 1.0f;
        public float timeoutSeconds = 15f;
        public string bearerEnvVarName = "XRAI_AI_BEARER_TOKEN";
    }

    [CreateAssetMenu(fileName = "VoiceConfigurationProfile", menuName = "XR AI Toolkit/Profiles/Voice Configuration Profile")]
    public sealed class VoiceConfigurationProfileAsset : XraiVersionedProfileAsset
    {
        public SttProviderProfileAsset sttProfile;
        public TtsProviderProfileAsset ttsProfile;
        public int sampleRate = 16000;
        public int maxRecordingSeconds = 15;
        public bool halfDuplex = true;
    }

    [CreateAssetMenu(fileName = "ActionConfigurationProfile", menuName = "XR AI Toolkit/Profiles/Action Configuration Profile")]
    public sealed class ActionConfigurationProfileAsset : XraiVersionedProfileAsset
    {
        public List<string> allowedActionIds = new List<string>();
        public List<string> allowedTargetObjectIds = new List<string>();
        public bool requireConfirmation = false;
    }

    [CreateAssetMenu(fileName = "DeploymentProfile", menuName = "XR AI Toolkit/Profiles/Deployment Profile")]
    public sealed class DeploymentProfileAsset : XraiVersionedProfileAsset
    {
        public DeploymentEnvironmentKind environment = DeploymentEnvironmentKind.EditorLocalhost;
        public string overrideBaseEndpoint = "http://127.0.0.1:11434";
        public bool allowCleartextHttpOnLan = true;
    }
}
