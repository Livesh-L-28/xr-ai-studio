using XRAI.Toolkit.Runtime.Configuration;
using XRAI.Toolkit.Runtime.Providers;
using XRAI.Toolkit.Runtime.Workflow;

namespace XRAI.Toolkit.Runtime.Configuration
{
    /// <summary>
    /// Deterministic runtime & editor configuration resolver enforcing precedence:
    /// DeploymentOverride (endpoint only) > Explicit Node Override > Assigned Profile > Component Default.
    /// Zero UnityEditor dependencies so Editor Playground and Standalone/Android runtime behave identically.
    /// </summary>
    public static class XraiConfigResolver
    {
        public static LlmGenerationOptions ResolveLlmOptions(
            WorkflowNode node,
            LlmProviderProfileAsset profile,
            DeploymentProfileAsset deployment,
            string systemPromptOverride = null)
        {
            var opts = new LlmGenerationOptions();

            // 1. Profile layer
            if (profile != null)
            {
                opts.ProviderKind = profile.providerKind;
                opts.EndpointUrl = profile.endpointUrl;
                opts.Model = profile.model;
                opts.BearerEnvVarName = profile.bearerEnvVarName;
                opts.AzureApiVersion = profile.azureApiVersion;
                opts.Temperature = profile.temperature;
                opts.TopP = profile.topP;
                opts.MaxTokens = profile.maxOutputTokens;
                opts.ContextWindowTokens = profile.contextWindowTokens;
                opts.TimeoutSeconds = profile.timeoutSeconds;
                opts.StructuredJsonOutput = profile.structuredJsonOutput;
                opts.DisableReasoning = profile.disableReasoning;
                opts.StopSequences = profile.stopSequences;
            }

            // 2. Explicit Node override layer
            if (node != null)
            {
                if (!string.IsNullOrWhiteSpace(node.ProviderMode))
                {
                    switch (node.ProviderMode.Trim().ToLowerInvariant())
                    {
                        case "ollama": opts.ProviderKind = LlmProviderKind.Ollama; break;
                        case "openai_compatible": opts.ProviderKind = LlmProviderKind.OpenAiCompatible; break;
                        case "gemini": opts.ProviderKind = LlmProviderKind.Gemini; break;
                        case "claude": opts.ProviderKind = LlmProviderKind.Claude; break;
                        case "azure_openai": opts.ProviderKind = LlmProviderKind.AzureOpenAi; break;
                        case "rest": opts.ProviderKind = LlmProviderKind.GenericRest; break;
                        case "mock": opts.ProviderKind = LlmProviderKind.Mock; break;
                    }
                }
                if (node.OverrideEndpointUrl || profile == null)
                {
                    if (!string.IsNullOrWhiteSpace(node.EndpointUrl)) opts.EndpointUrl = node.EndpointUrl;
                }
                if (node.OverrideModel || profile == null)
                {
                    if (!string.IsNullOrWhiteSpace(node.Model)) opts.Model = node.Model;
                }
                if (node.OverrideGenerationParams || profile == null)
                {
                    opts.Temperature = node.Temperature;
                    opts.TopP = node.TopP;
                    opts.TopK = node.LlmTopK;
                    opts.Seed = node.Seed;
                    opts.MaxTokens = node.MaxTokens;
                    opts.ContextWindowTokens = node.ContextWindowTokens;
                    opts.TimeoutSeconds = node.TimeoutSeconds;
                    opts.DisableReasoning = node.DisableReasoning;
                    opts.StructuredJsonOutput = node.StructuredJsonOutput;
                    opts.AzureApiVersion = node.AzureApiVersion;
                }
                if (!string.IsNullOrWhiteSpace(node.BearerEnvVarName))
                {
                    opts.BearerEnvVarName = node.BearerEnvVarName;
                }
                opts.SystemPrompt = systemPromptOverride ?? node.SystemPrompt;
            }

            // 3. Deployment override (environment-specific endpoint only; never weakens security)
            if (deployment != null && !string.IsNullOrWhiteSpace(deployment.overrideBaseEndpoint))
            {
                opts.EndpointUrl = deployment.overrideBaseEndpoint.Trim();
            }

            return opts;
        }

        public static DeploymentProfileAsset ActiveDeploymentProfile { get; set; }

        public static (string kbId, string mode, string chunking, int chunkSize, int chunkOverlap, int topK, string embeddingModel) ResolveKnowledgeSettings(
            WorkflowNode node,
            KnowledgeBaseProfileAsset profile)
        {
            bool useNode = node != null && (node.OverrideProfileSettings || profile == null);
            string kbId = useNode ? node.KnowledgeBaseId : (!string.IsNullOrWhiteSpace(profile.knowledgeBaseId) ? profile.knowledgeBaseId : node?.KnowledgeBaseId ?? "kb-local");
            string mode = useNode ? node.RetrievalMode : (!string.IsNullOrWhiteSpace(profile.retrievalMode) ? profile.retrievalMode : "lexical");
            string chunking = useNode ? node.ChunkingMode : (!string.IsNullOrWhiteSpace(profile?.chunkingMode) ? profile.chunkingMode : "fixed");
            int chunkSize = useNode ? node.ChunkSize : profile.chunkSizeChars;
            int chunkOverlap = useNode ? node.ChunkOverlap : profile.chunkOverlapChars;
            int topK = useNode ? node.TopK : profile.topK;
            string emb = useNode && !string.IsNullOrWhiteSpace(node.EmbeddingModel) ? node.EmbeddingModel : (profile?.embeddingProfile != null ? profile.embeddingProfile.model : "all-minilm:22m");
            return (kbId, mode, chunking, chunkSize, chunkOverlap, topK, emb);
        }

        public static (string role, string instructions, string template) ResolveSystemPrompt(
            WorkflowNode node,
            SystemPromptTemplateAsset profile)
        {
            bool useNode = node != null && (node.OverrideProfileSettings || profile == null);
            string role = useNode ? node.SystemRole : (!string.IsNullOrWhiteSpace(profile.assistantRole) ? profile.assistantRole : node?.SystemRole ?? "XR AI Assistant");
            string instr = useNode ? node.SystemPrompt : (!string.IsNullOrWhiteSpace(profile.instructions) ? profile.instructions : node?.SystemPrompt ?? string.Empty);
            string tmpl = useNode ? (node?.PromptTemplate ?? "{role}\n{instructions}") : (!string.IsNullOrWhiteSpace(profile.template) ? profile.template : "{role}\n{instructions}");
            return (role, instr, tmpl);
        }

        public static (bool enabled, string sessionId, int maxTurns, int tokenBudget, bool persist) ResolveMemorySettings(
            WorkflowNode node,
            MemoryProfileAsset profile)
        {
            bool useNode = node != null && (node.OverrideProfileSettings || profile == null);
            bool enabled = useNode ? (node?.MemoryEnabled ?? true) : profile.enabled;
            string sessionId = node != null ? node.SessionId : (profile?.sessionId ?? string.Empty);
            int maxTurns = useNode ? node.MaxRetainedTurns : profile.maxTurns;
            int budget = useNode ? node.HistoryTokenBudget : profile.historyTokenBudget;
            bool persist = useNode ? node.PersistToDisk : profile.persistToDisk;
            return (enabled, sessionId, maxTurns, budget, persist);
        }

        public static (string endpoint, string language, string model, float timeout) ResolveSttSettings(
            WorkflowNode node,
            SttProviderProfileAsset profile)
        {
            bool useNode = node != null && (node.OverrideProfileSettings || profile == null);
            string endpoint = useNode ? node.SttEndpointUrl : (!string.IsNullOrWhiteSpace(profile.endpointUrl) ? profile.endpointUrl : node?.SttEndpointUrl ?? string.Empty);
            string lang = useNode ? node.Language : (!string.IsNullOrWhiteSpace(profile.language) ? profile.language : "en");
            string model = useNode ? (!string.IsNullOrWhiteSpace(node?.SttModel) ? node.SttModel : "base") : (!string.IsNullOrWhiteSpace(profile.model) ? profile.model : "base");
            float timeout = useNode ? (node != null && node.SttTimeoutSeconds > 0f ? node.SttTimeoutSeconds : 15f) : (profile.timeoutSeconds > 0f ? profile.timeoutSeconds : 15f);
            return (endpoint, lang, model, timeout);
        }

        public static (string endpoint, string voiceId, string language, float speed, bool splitSentences) ResolveTtsSettings(
            WorkflowNode node,
            TtsProviderProfileAsset profile)
        {
            bool useNode = node != null && (node.OverrideProfileSettings || profile == null);
            string endpoint = useNode ? node.TtsEndpointUrl : (!string.IsNullOrWhiteSpace(profile.endpointUrl) ? profile.endpointUrl : node?.TtsEndpointUrl ?? string.Empty);
            string voiceId = useNode ? node.VoiceId : (!string.IsNullOrWhiteSpace(profile.voiceId) ? profile.voiceId : "default");
            string lang = useNode ? node.Language : (!string.IsNullOrWhiteSpace(profile.language) ? profile.language : "en");
            float speed = useNode ? node.SpeechRate : (profile.speechRate > 0f ? profile.speechRate : 1.0f);
            bool split = node != null ? node.TtsSplitSentences : true;
            return (endpoint, voiceId, lang, speed, split);
        }
    }
}
