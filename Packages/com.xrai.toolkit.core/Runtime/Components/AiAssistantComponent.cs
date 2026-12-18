using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Events;
using XRAI.Toolkit.Runtime;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Memory;
using XRAI.Toolkit.Runtime.Providers;

namespace XRAI.Toolkit.Components
{
    [Serializable] public sealed class StringUnityEvent : UnityEvent<string> { }

    /// <summary>
    /// Beginner-friendly standalone AI Assistant component (works with or without VR Builder).
    /// Supports Mock, Ollama, OpenAI-compatible, and Generic REST with UnityEvents and stale-object protection.
    /// </summary>
    [AddComponentMenu("XR AI Toolkit/AI Assistant")]
    public class AiAssistantComponent : MonoBehaviour
    {
        [Header("Provider Configuration")]
        [SerializeField] private LlmProviderKind providerKind = LlmProviderKind.Mock;
        [SerializeField] private string endpointUrl = "http://127.0.0.1:11434";
        [SerializeField] private string model = "qwen3:4b";
        [TextArea(2, 4)] [SerializeField] private string systemPrompt = "You are a helpful XR assistant.";
        [SerializeField] private string sessionId = "sess-quick-1";
        [SerializeField] private string knowledgeBaseId = string.Empty;
        [SerializeField] private string bearerEnvVarName = "XRAI_AI_BEARER_TOKEN";
        [SerializeField] private float timeoutSeconds = 30f;

        [Header("Events")]
        public StringUnityEvent OnResponse = new StringUnityEvent();
        public StringUnityEvent OnClarification = new StringUnityEvent();
        public StringUnityEvent OnError = new StringUnityEvent();
        public UnityEvent OnCompleted = new UnityEvent();
        public UnityEvent OnCancelled = new UnityEvent();

        private readonly ReliableAiExecutor _executor = new ReliableAiExecutor(maxConcurrent: 1, maxQueueDepth: 8);
        private CancellationTokenSource _cts;
        private bool _isAlive = true;

        public string LastAnswer { get; private set; } = string.Empty;
        public string LastError { get; private set; } = string.Empty;
        public bool IsBusy { get; private set; }

        private void OnDestroy()
        {
            _isAlive = false;
            CancelActiveRequest();
        }

        public void ConfigureSession(string sid)
        {
            if (!string.IsNullOrWhiteSpace(sid)) sessionId = sid.Trim();
        }

        /// <summary>
        /// Auto-binds compatible scene components only when unambiguous (count == 1).
        /// Reports ambiguous components instead of selecting arbitrarily.
        /// </summary>
        public bool AutoBindUnambiguous(out string report)
        {
            var notes = new System.Collections.Generic.List<string>();
            bool allClean = true;

            var kbs = FindObjectsByType<AiKnowledgeAssistantComponent>(FindObjectsSortMode.None);
            if (kbs.Length == 1)
            {
                kbs[0].Bind(this, knowledgeBaseId);
                notes.Add($"Bound AiKnowledgeAssistantComponent on '{kbs[0].gameObject.name}'.");
            }
            else if (kbs.Length > 1)
            {
                allClean = false;
                notes.Add($"Ambiguous AiKnowledgeAssistantComponent ({kbs.Length} found); bind manually.");
            }

            var observers = FindObjectsByType<AiSceneObserverComponent>(FindObjectsSortMode.None);
            if (observers.Length == 1)
            {
                notes.Add($"Verified single AiSceneObserverComponent '{observers[0].ObjectId}'.");
            }
            else if (observers.Length > 1)
            {
                allClean = false;
                notes.Add($"Ambiguous AiSceneObserverComponent ({observers.Length} found); bind manually.");
            }

            report = notes.Count == 0 ? "No optional sibling components found." : string.Join(" ", notes);
            return allClean;
        }

        public void SetSystemPrompt(string sysPrompt)
        {
            if (!string.IsNullOrEmpty(sysPrompt)) systemPrompt = sysPrompt;
        }

        public void ConfigureProvider(LlmProviderKind kind, string url = "", string modelId = "", string sysPrompt = "")
        {
            providerKind = kind;
            if (!string.IsNullOrEmpty(url)) endpointUrl = url;
            if (!string.IsNullOrEmpty(modelId)) model = modelId;
            if (!string.IsNullOrEmpty(sysPrompt)) systemPrompt = sysPrompt;
        }

        public void Ask(string question) => _ = AskAsync(question);

        public Task<AiQueryResponse> AskAsync(string question) => AskAsync(question, null);

        public void CancelActiveRequest()
        {
            if (_cts != null && !_cts.IsCancellationRequested)
            {
                _cts.Cancel();
            }
        }

        public async Task<AiQueryResponse> AskAsync(string question, System.Collections.Generic.IReadOnlyList<KnowledgeEvidence> evidence)
        {
            CancelActiveRequest();
            _cts?.Dispose();
            _cts = new CancellationTokenSource();
            IsBusy = true;

            IAiAssistantProvider provider = CreateProvider();
            XrContextSnapshot snap = XraiToolkitServices.ContextProvider != null
                ? XraiToolkitServices.ContextProvider.CaptureContext(sessionId, gameObject.name, "quick_ask")
                : new XrContextSnapshot { SessionId = sessionId, KnowledgeBaseId = knowledgeBaseId };

            var prior = SessionMemoryStore.GetTurns(sessionId);
            if (prior.Count > 0)
            {
                snap.Properties["conversation_history"] = Newtonsoft.Json.JsonConvert.SerializeObject(prior);
            }

            if (evidence != null && evidence.Count > 0)
            {
                var sb = new System.Text.StringBuilder();
                foreach (KnowledgeEvidence ev in evidence)
                {
                    sb.AppendLine($"[{ev.SourceTitle} #{ev.ChunkId}]: {ev.Content}");
                }
                snap.Properties["retrieved_evidence"] = sb.ToString().Trim();
            }

            var req = new AiQueryRequest
            {
                SessionId = sessionId,
                KnowledgeBaseId = knowledgeBaseId,
                Question = question ?? string.Empty,
                Context = snap
            };
            SessionMemoryStore.AppendTurn(sessionId, "user", req.Question);

            AiQueryResponse resp = await _executor.ExecuteAsync(
                provider,
                req,
                new RetryPolicy { MaxRetries = 1 },
                () => _isAlive && this != null,
                _cts.Token);

            IsBusy = false;
            if (!_isAlive || this == null) return resp;

            if (resp.Status == AiRequestStatus.Succeeded)
            {
                LastAnswer = resp.Answer;
                SessionMemoryStore.AppendTurn(sessionId, "assistant", resp.Answer);
                OnResponse?.Invoke(resp.Answer);
                OnCompleted?.Invoke();
            }
            else if (resp.Status == AiRequestStatus.ClarificationRequired)
            {
                OnClarification?.Invoke(resp.ClarificationQuestion);
            }
            else if (resp.Status == AiRequestStatus.Cancelled)
            {
                OnCancelled?.Invoke();
            }
            else
            {
                LastError = resp.Error?.Message ?? resp.Status.ToString();
                OnError?.Invoke(LastError);
            }
            return resp;
        }

        private IAiAssistantProvider CreateProvider()
        {
            if (XraiToolkitServices.Provider != null && providerKind == LlmProviderKind.Mock)
            {
                return XraiToolkitServices.Provider;
            }
            var opts = new LlmGenerationOptions
            {
                ProviderKind = providerKind,
                EndpointUrl = endpointUrl,
                Model = model,
                SystemPrompt = systemPrompt,
                TimeoutSeconds = timeoutSeconds,
                BearerEnvVarName = bearerEnvVarName
            };
            return providerKind switch
            {
                LlmProviderKind.Ollama => new OllamaLlmProvider(opts),
                LlmProviderKind.OpenAiCompatible => new OpenAiCompatibleLlmProvider(opts, new EnvCred(bearerEnvVarName)),
                LlmProviderKind.GenericRest => new RestAiAssistantProvider(new AiRuntimeConfiguration { EndpointUrl = endpointUrl, TimeoutSeconds = timeoutSeconds, KnowledgeBaseId = knowledgeBaseId }, new EnvCred(bearerEnvVarName)),
                _ => new MockAiAssistantProvider()
            };
        }

        private sealed class EnvCred : ICredentialProvider
        {
            private readonly string _var;
            public EnvCred(string varName) => _var = varName;
            public string GetBearerToken() => string.IsNullOrWhiteSpace(_var) ? null : Environment.GetEnvironmentVariable(_var);
        }
    }
}
