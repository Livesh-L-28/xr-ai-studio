using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using XRAI.Toolkit.Runtime.Agents;
using XRAI.Toolkit.Runtime.Configuration;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Evaluation;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Providers;
using XRAI.Toolkit.Runtime.Tools;
using XRAI.Toolkit.Runtime.Vision;
using XRAI.Toolkit.Runtime.Workflow;

namespace XRAI.Toolkit.Studio.Editor
{
    /// <summary>Shared executable manager operations. No private duplicate stores or fixture provider statuses.</summary>
    public static class XraiAdvancedManagementOperations
    {
        private sealed class Credential : ICredentialProvider
        {
            private readonly string _name;
            public Credential(string name) => _name = name;
            public string GetBearerToken() => string.IsNullOrWhiteSpace(_name) ? null : Environment.GetEnvironmentVariable(_name);
        }

        public static LlmGenerationOptions SnapshotProvider(LlmProviderProfileAsset profile, string systemPrompt = null)
        {
            if (profile == null) throw new ArgumentException("Select a provider profile.");
            var options = XraiConfigResolver.ResolveLlmOptions(null, profile, XraiConfigResolver.ActiveDeploymentProfile);
            if (systemPrompt != null) options.SystemPrompt = systemPrompt;
            if (options.ProviderKind != LlmProviderKind.Mock && string.IsNullOrWhiteSpace(options.Model)) throw new ArgumentException("Select a model/deployment.");
            return options;
        }

        public static IAiAssistantProvider CreateProvider(LlmGenerationOptions options)
        {
            var credentials = new Credential(options.BearerEnvVarName);
            switch (options.ProviderKind)
            {
                case LlmProviderKind.Ollama: return new OllamaLlmProvider(options);
                case LlmProviderKind.OpenAiCompatible: return new OpenAiCompatibleLlmProvider(options, credentials);
                case LlmProviderKind.Gemini: return new GeminiLlmProvider(options, credentials);
                case LlmProviderKind.Claude: return new ClaudeLlmProvider(options, credentials);
                case LlmProviderKind.AzureOpenAi: return new AzureOpenAiLlmProvider(options, credentials);
                case LlmProviderKind.GenericRest: return new RestAiAssistantProvider(new AiRuntimeConfiguration { EndpointUrl = options.EndpointUrl, TimeoutSeconds = options.TimeoutSeconds }, credentials);
                case LlmProviderKind.Mock: return new MockAiAssistantProvider();
                default: throw new ArgumentException("Unsupported provider kind.");
            }
        }

        public static WorkflowNode CreateKnowledgeNode(KnowledgeBaseProfileAsset profile, string documentPathOverride = null)
        {
            if (profile == null) throw new ArgumentException("Select a knowledge-base profile.");
            if (string.IsNullOrWhiteSpace(profile.knowledgeBaseId) || profile.chunkSizeChars < 1 || profile.chunkOverlapChars < 0 ||
                profile.chunkOverlapChars >= profile.chunkSizeChars || profile.topK < 1)
                throw new ArgumentException("Configure a collection ID, positive chunk size/top-k and overlap smaller than the chunk size.");
            return new WorkflowNode { NodeType = "rag", KnowledgeBaseId = profile.knowledgeBaseId, RetrievalMode = profile.retrievalMode,
                DocumentPath = string.IsNullOrWhiteSpace(documentPathOverride) ? profile.documentPath : documentPathOverride,
                DocumentParserEndpoint = profile.documentParserEndpoint, DocumentParserTokenEnvVar = profile.documentParserTokenEnvVar,
                OcrProviderId = profile.ocrProviderId,
                ChunkingMode = profile.chunkingMode, ChunkSize = profile.chunkSizeChars, ChunkOverlap = profile.chunkOverlapChars,
                TopK = profile.topK, RetrievalThreshold = profile.minScoreThreshold, VectorBackend = profile.vectorBackend,
                VectorServiceUrl = profile.vectorServiceUrl, VectorTokenEnvVarName = profile.vectorTokenEnvVarName,
                EmbeddingEndpointUrl = profile.embeddingProfile != null ? profile.embeddingProfile.endpointUrl : "http://127.0.0.1:11434",
                EmbeddingModel = profile.embeddingProfile != null ? profile.embeddingProfile.model : "all-minilm:22m" };
        }

        public static async Task<AiQueryResponse> QueryProviderAsync(LlmGenerationOptions options, string question, CancellationToken token,
            IAiAssistantProvider providerOverride = null)
        {
            if (string.IsNullOrWhiteSpace(question)) throw new ArgumentException("Enter an inference prompt.");
            token.ThrowIfCancellationRequested();
            var provider = providerOverride ?? CreateProvider(options);
            var timer = Stopwatch.StartNew();
            var request = new AiQueryRequest { Question = question, SessionId = "manager-" + Guid.NewGuid().ToString("N") };
            var result = await provider.QueryAsync(request, token);
            token.ThrowIfCancellationRequested();
            int prompt = provider is OllamaLlmProvider ollama ? ollama.LastPromptTokens : 0;
            int completion = provider is OllamaLlmProvider ol ? ol.LastCompletionTokens
                : provider is OpenAiCompatibleLlmProvider openAi ? openAi.LastTotalTokens
                : provider is CloudHttpLlmProvider cloud ? cloud.LastTotalTokens : 0;
            WorkflowRunner.GlobalCostTracker?.Record(request.RequestId, options.ProviderKind.ToString(), options.Model, prompt, completion, timer.Elapsed.TotalMilliseconds);
            return result ?? new AiQueryResponse { RequestId = request.RequestId, Status = AiRequestStatus.Failed,
                Error = new AiError { Code = "NULL_PROVIDER_RESPONSE", Message = "Provider returned no response." } };
        }

        public static async Task<MultiAgentExecutionResult> RunAgentsAsync(XraiAgentManagerProfileAsset profile, string task, CancellationToken token)
        {
            if (profile == null || profile.roles == null || profile.roles.Count == 0) throw new ArgumentException("Configure at least one agent role.");
            if (string.IsNullOrWhiteSpace(task) || profile.maxSteps < 1 || profile.timeBudgetSeconds <= 0 || float.IsNaN(profile.timeBudgetSeconds) || float.IsInfinity(profile.timeBudgetSeconds))
                throw new ArgumentException("Configure a task and positive agent step/time limits.");
            var roles = profile.roles.Select(role =>
            {
                if (role == null || string.IsNullOrWhiteSpace(role.agentId)) throw new ArgumentException("Every agent needs a unique ID and provider.");
                return new AgentRoleSpec { AgentId = role.agentId, Role = role.role, SystemInstruction = role.instructions,
                    Provider = CreateProvider(SnapshotProvider(role.provider, role.instructions)) };
            }).ToArray();
            if (roles.Select(role => role.AgentId).Distinct(StringComparer.Ordinal).Count() != roles.Length) throw new ArgumentException("Agent IDs must be unique.");
            var runner = new MultiAgentOrchestrator { MaxSteps = profile.maxSteps, TimeBudget = TimeSpan.FromSeconds(profile.timeBudgetSeconds) };
            foreach (var role in roles) runner.RegisterAgent(role);
            return await runner.RunSequentialAsync(task, "manager-agent-" + Guid.NewGuid().ToString("N"), token);
        }

        public static ManagedAgentRole AddAgentTemplateRole(XraiAgentManagerProfileAsset profile, string templateId)
        {
            if (profile == null) throw new ArgumentException("Select a saved agent profile.");
            if (!AgentTemplateRegistry.TryGet(templateId, out AgentTemplateProfile template))
                throw new ArgumentException("Select a registered agent template.");
            if (profile.roles == null) profile.roles = new List<ManagedAgentRole>();
            if (profile.roles.Any(role => role != null && string.Equals(role.agentId, template.TemplateId, StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("This profile already contains the selected template role.");

            var role = new ManagedAgentRole
            {
                agentId = template.TemplateId,
                role = template.Role,
                instructions = template.SystemInstruction
            };
            profile.roles.Add(role);
            return role;
        }

        public static int ApplyToolPolicy(XraiToolPolicyProfileAsset profile, XraiToolRegistry registry)
        {
            if (profile == null || registry == null) throw new ArgumentException("Select a tool policy and configure the host registry.");
            var known = registry.ListTools();
            var allowed = new HashSet<string>(profile.allowedToolIds ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            if (allowed.Any(id => string.IsNullOrWhiteSpace(id) || !known.Any(tool => string.Equals(tool.ToolId, id, StringComparison.OrdinalIgnoreCase))))
                throw new ArgumentException("Policy references an unregistered tool; register its host handler before applying permissions.");
            foreach (var tool in known) registry.SetAllowed(tool.ToolId, allowed.Contains(tool.ToolId));
            WorkflowRunner.EnablePiiRedaction = profile.redactDiagnostics;
            if (WorkflowRunner.GlobalCostTracker != null)
            {
                WorkflowRunner.GlobalCostTracker.MaxTotalTokens = Math.Max(0, profile.maxRecordedTokens);
                WorkflowRunner.GlobalCostTracker.MaxBudgetUsd = Math.Max(0, profile.maxEstimatedCostUsd);
            }
            return allowed.Count;
        }

        public static Task<XraiToolExecutionResult> InvokeToolAsync(XraiToolRegistry registry, string toolId, string parametersJson,
            bool dryRun, bool confirmedForThisCall, CancellationToken token)
        {
            if (registry == null || string.IsNullOrWhiteSpace(toolId)) throw new ArgumentException("Select a registered tool.");
            token.ThrowIfCancellationRequested();
            var parameters = JsonConvert.DeserializeObject<Dictionary<string, string>>(parametersJson ?? "{}")
                ?? throw new ArgumentException("Tool arguments must be a JSON object.");
            // Materialize once. The human confirmation applies to exactly these parameters in this operation.
            return registry.InvokeAsync(toolId, "manager-tool-" + Guid.NewGuid().ToString("N"), new ReadOnlyDictionary<string, string>(parameters), confirmedForThisCall, dryRun, token);
        }

        public static async Task<VisionAnalysisResult> AnalyzeImageAsync(XraiVisionManagerProfileAsset profile, byte[] image, string mimeType,
            string question, CancellationToken token, IVisionProvider providerOverride = null)
        {
            if (profile == null || image == null || image.Length == 0 || image.Length > 20 * 1024 * 1024)
                throw new ArgumentException("Select a vision profile and a nonempty image smaller than 20 MB.");
            if (!Uri.TryCreate(profile.endpointUrl, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                throw new ArgumentException("Configure an HTTP(S) vision endpoint.");
            var request = new VisionFrameRequest { ImageBytes = image, MimeType = mimeType, Prompt = question, Task = profile.task,
                ConfidenceThreshold = profile.confidenceThreshold };
            if (providerOverride != null) return await providerOverride.AnalyzeAsync(request, token);
            using (var provider = new HttpVisionProviderClient(profile.providerId, profile.endpointUrl, timeout: TimeSpan.FromSeconds(Math.Max(1, profile.timeoutSeconds)), tokenEnvVar: profile.bearerTokenEnvVarName))
                return await provider.AnalyzeAsync(request, token);
        }

        public static OcrService ConfigureOcrService(XraiVisionManagerProfileAsset profile, IVisionProvider providerOverride = null)
        {
            if (profile == null || string.IsNullOrWhiteSpace(profile.providerId) || string.IsNullOrWhiteSpace(profile.endpointUrl))
                throw new ArgumentException("Select a Vision Manager profile with a provider ID and endpoint.");
            bool ownsProvider = providerOverride == null;
            IVisionProvider provider = providerOverride ?? new HttpVisionProviderClient(profile.providerId, profile.endpointUrl,
                timeout: TimeSpan.FromSeconds(Math.Max(1, profile.timeoutSeconds)), tokenEnvVar: profile.bearerTokenEnvVarName);
            var registry = new OcrProviderRegistry();
            registry.Register(new VisionOcrProviderAdapter(provider, ownsProvider));
            return new OcrService(registry);
        }

        public static IReadOnlyList<EvaluationTestCase> ParseDataset(string json, int maxCases)
        {
            if (string.IsNullOrWhiteSpace(json) || maxCases < 1 || maxCases > 10000) throw new ArgumentException("Select a JSON array dataset and a case limit from 1 to 10000.");
            var cases = JsonConvert.DeserializeObject<List<EvaluationTestCase>>(json);
            if (cases == null || cases.Count == 0 || cases.Count > maxCases || cases.Any(item => item == null || string.IsNullOrWhiteSpace(item.TestCaseId) || string.IsNullOrWhiteSpace(item.Question)))
                throw new ArgumentException("Dataset cases require IDs/questions and must fit the configured count limit.");
            if (cases.Select(item => item.TestCaseId).Distinct(StringComparer.Ordinal).Count() != cases.Count)
                throw new ArgumentException("Evaluation test IDs must be unique.");
            foreach (var item in cases) if (!EvaluationRunner.TryParseExpectedStatus(item.ExpectedResult, out _)) throw new ArgumentException("Every expected result must be a named request status.");
            return cases;
        }

        public static async Task<EvaluationReport> EvaluateDatasetAsync(LlmGenerationOptions options, IReadOnlyList<EvaluationTestCase> cases,
            CancellationToken token, IAiAssistantProvider providerOverride = null)
        {
            if (options == null || cases == null || cases.Count == 0) throw new ArgumentException("Configure a provider and nonempty dataset.");
            var provider = providerOverride ?? CreateProvider(options);
            var runner = new EvaluationRunner();
            var results = new List<EvaluationResult>();
            foreach (var test in cases)
            {
                token.ThrowIfCancellationRequested();
                var request = new AiQueryRequest { Question = test.Question, SessionId = "manager-eval-" + Guid.NewGuid().ToString("N") };
                var response = await provider.QueryAsync(request, token);
                token.ThrowIfCancellationRequested();
                // Provider provenance is derived from the actual selected provider, never from a dataset's requested mode.
                var actual = new EvaluationTestCase { TestCaseId = test.TestCaseId, Domain = test.Domain,
                    EvaluationMode = options.ProviderKind == LlmProviderKind.Mock ? "mock" : "live", Question = test.Question,
                    ExpectedIntent = test.ExpectedIntent, ExpectedResult = test.ExpectedResult, ProposedAction = test.ProposedAction, ObservedState = test.ObservedState };
                results.Add(runner.EvaluateSingle(actual, null, provider.ProviderName, request, response));
            }
            return runner.BuildReport(null, results);
        }

        public static IReadOnlyList<RagSemanticEvaluationCase> ParseRagSemanticDataset(string json, int maxCases)
        {
            if (string.IsNullOrWhiteSpace(json) || maxCases < 1 || maxCases > 10000)
                throw new ArgumentException("Select a semantic RAG JSON dataset and a case limit from 1 to 10000.");
            var cases = JsonConvert.DeserializeObject<List<RagSemanticEvaluationCase>>(json);
            if (cases == null || cases.Count == 0 || cases.Count > maxCases || cases.Any(x => x == null ||
                string.IsNullOrWhiteSpace(x.CaseId) || string.IsNullOrWhiteSpace(x.Question) || string.IsNullOrWhiteSpace(x.ReferenceAnswer)))
                throw new ArgumentException("Semantic RAG cases require unique IDs, questions and reference answers, within the configured count limit.");
            if (cases.Select(x => x.CaseId).Distinct(StringComparer.Ordinal).Count() != cases.Count)
                throw new ArgumentException("Semantic RAG evaluation case IDs must be unique.");
            return cases;
        }

        public static async Task<RagSemanticEvaluationDatasetReport> EvaluateRagWorkflowAsync(WorkflowAsset workflow,
            IReadOnlyList<RagSemanticEvaluationCase> cases, EmbeddingProviderProfileAsset embeddingProfile,
            double minimumSimilarity, CancellationToken token)
        {
            if (workflow == null) throw new ArgumentNullException(nameof(workflow));
            if (embeddingProfile == null) throw new ArgumentNullException(nameof(embeddingProfile));
            IEmbeddingProvider embeddings;
            if (string.Equals(embeddingProfile.providerType, "ollama", StringComparison.OrdinalIgnoreCase))
                embeddings = new OllamaEmbeddingProvider(embeddingProfile.endpointUrl, embeddingProfile.model);
            else if (string.Equals(embeddingProfile.providerType, "openai_compatible", StringComparison.OrdinalIgnoreCase))
                embeddings = new OpenAiEmbeddingProvider(embeddingProfile.endpointUrl, embeddingProfile.model, new Credential(embeddingProfile.bearerEnvVarName));
            else throw new ArgumentException("Select a supported semantic embedding provider profile.");
            return await RagSemanticEvaluationDatasetRunner.RunAsync(workflow.LoadGraph(), cases, embeddings, minimumSimilarity, token).ConfigureAwait(false);
        }
    }
}
