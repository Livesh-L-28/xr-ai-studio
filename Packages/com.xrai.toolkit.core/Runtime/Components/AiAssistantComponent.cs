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
        [SerializeField] private string azureApiVersion = "2024-10-21";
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

        public string SessionId
        {
            get
            {
                if (string.IsNullOrWhiteSpace(sessionId) || sessionId == "sess-quick-1")
                    sessionId = "sess-" + Guid.NewGuid().ToString("N");
                return sessionId;
            }
        }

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

        public Task<AiQueryResponse> AskAsync(string question) => RunRequestAsync(question, null, true);

        public Task<AiQueryResponse> AskAsync(string question, System.Collections.Generic.IReadOnlyList<KnowledgeEvidence> evidence)
            => RunRequestAsync(question, evidence, false);

        public void CancelActiveRequest()
        {
            try { _cts?.Cancel(); }
            catch (AggregateException) { /* A provider's cancellation callback must not prevent cleanup. */ }
        }

        private bool IsCurrent(CancellationTokenSource request) => _isAlive && this != null && ReferenceEquals(_cts, request);

        private async Task<AiQueryResponse> RunRequestAsync(string question,
            System.Collections.Generic.IReadOnlyList<KnowledgeEvidence> evidence, bool retrieveKnowledge)
        {
            if (!_isAlive || this == null) return new AiQueryResponse { Status = AiRequestStatus.Cancelled };
            var previous = _cts;
            var current = new CancellationTokenSource();
            _cts = current;
            IsBusy = true;
            LastError = string.Empty;
            try { previous?.Cancel(); }
            catch (AggregateException) { }
            var token = current.Token;
            string requestSession = SessionId;
            try
            {
                AiQueryResponse response;
                try
                {
                    token.ThrowIfCancellationRequested();
                    if (retrieveKnowledge)
                    {
                        var knowledge = GetComponent<AiKnowledgeAssistantComponent>();
                        if (knowledge != null && knowledge.isActiveAndEnabled)
                        {
                            var retrieved = await AwaitRequestAsync(knowledge.RetrieveAsync(question, token), token);
                            token.ThrowIfCancellationRequested();
                            if (!IsCurrent(current)) throw new OperationCanceledException(token);
                            if (retrieved == null || !retrieved.Supported || retrieved.Status != KnowledgeRetrievalStatus.Succeeded || retrieved.Evidence == null || retrieved.Evidence.Count == 0)
                            {
                                response = new AiQueryResponse { Status = AiRequestStatus.ClarificationRequired,
                                    SessionId = requestSession,
                                    ClarificationQuestion = "No supporting document evidence was found. Provide a relevant document or clarify the question." };
                                return PublishResponse(response, current, requestSession);
                            }
                            evidence = retrieved.Evidence;
                        }
                    }

                    token.ThrowIfCancellationRequested();
                    if (!IsCurrent(current)) throw new OperationCanceledException(token);
                    IAiAssistantProvider provider = CreateProvider();
                    XrContextSnapshot snap = XraiToolkitServices.ContextProvider != null
                        ? XraiToolkitServices.ContextProvider.CaptureContext(requestSession, gameObject.name, "quick_ask")
                        : new XrContextSnapshot { SessionId = requestSession, KnowledgeBaseId = knowledgeBaseId };
                    if (snap == null) throw new InvalidOperationException("Context provider returned no snapshot.");
                    var prior = SessionMemoryStore.GetTurns(requestSession);
                    if (prior.Count > 0)
                        snap.Properties["conversation_history"] = Newtonsoft.Json.JsonConvert.SerializeObject(prior);
                    if (evidence != null && evidence.Count > 0)
                    {
                        var sb = new System.Text.StringBuilder();
                        foreach (KnowledgeEvidence item in evidence)
                            if (item != null) sb.AppendLine($"[{item.SourceTitle} #{item.ChunkId}]: {item.Content}");
                        snap.Properties["retrieved_evidence"] = sb.ToString().Trim();
                    }
                    var request = new AiQueryRequest { SessionId = requestSession, KnowledgeBaseId = knowledgeBaseId,
                        Question = question ?? string.Empty, Context = snap };
                    token.ThrowIfCancellationRequested();
                    if (!IsCurrent(current)) throw new OperationCanceledException(token);
                    SessionMemoryStore.AppendTurn(requestSession, "user", request.Question);
                    response = await AwaitRequestAsync(_executor.ExecuteAsync(new RequestBoundProvider(provider), request,
                        new RetryPolicy { MaxRetries = 1 }, () => IsCurrent(current) && !token.IsCancellationRequested, token), token);
                    token.ThrowIfCancellationRequested();
                    if (!IsCurrent(current)) throw new OperationCanceledException(token);
                    if (response == null) throw new InvalidOperationException("Assistant provider returned no response.");
                }
                catch (OperationCanceledException)
                {
                    response = new AiQueryResponse { Status = AiRequestStatus.Cancelled, SessionId = requestSession };
                }
                catch (Exception)
                {
                    // Runtime/configuration failures must not expose credentials or provider payloads.
                    response = new AiQueryResponse { Status = AiRequestStatus.Failed, SessionId = requestSession,
                        Error = new AiError { Code = "ASSISTANT_REQUEST_FAILED", Message = "Assistant request failed. Verify provider and knowledge configuration." } };
                }
                return PublishResponse(response, current, requestSession);
            }
            finally
            {
                // A superseded operation must never clear a newer operation's busy state.
                if (ReferenceEquals(_cts, current)) { IsBusy = false; _cts = null; }
                current.Dispose();
            }
        }

        private AiQueryResponse PublishResponse(AiQueryResponse response, CancellationTokenSource current, string requestSession)
        {
            if (!IsCurrent(current)) return response;
            IsBusy = false;
            if (response.Status == AiRequestStatus.Succeeded)
            {
                LastAnswer = response.Answer;
                SessionMemoryStore.AppendTurn(requestSession, "assistant", response.Answer);
                InvokeListener(() => OnResponse?.Invoke(response.Answer));
                if (IsCurrent(current) && !current.IsCancellationRequested) InvokeListener(() => OnCompleted?.Invoke());
            }
            else if (response.Status == AiRequestStatus.ClarificationRequired)
                InvokeListener(() => OnClarification?.Invoke(response.ClarificationQuestion));
            else if (response.Status == AiRequestStatus.Cancelled)
                InvokeListener(() => OnCancelled?.Invoke());
            else
            {
                LastError = response.Error?.Message ?? response.Status.ToString();
                InvokeListener(() => OnError?.Invoke(LastError));
            }
            return response;
        }

        private static void InvokeListener(Action listener)
        {
            try { listener(); }
            catch (Exception) { Debug.LogWarning("An assistant event listener failed."); }
        }

        private static async Task<T> AwaitRequestAsync<T>(Task<T> operation, CancellationToken token)
        {
            var cancelled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using (token.Register(() => cancelled.TrySetResult(true)))
            {
                if (await Task.WhenAny(operation, cancelled.Task) != operation)
                {
                    // Observe late faults from providers that ignore cancellation.
                    _ = operation.ContinueWith(task => { var ignored = task.Exception; }, CancellationToken.None,
                        TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                    throw new OperationCanceledException(token);
                }
                token.ThrowIfCancellationRequested();
                return await operation;
            }
        }

        private sealed class RequestBoundProvider : IAiAssistantProvider
        {
            private readonly IAiAssistantProvider _inner;
            public RequestBoundProvider(IAiAssistantProvider inner) => _inner = inner;
            public string ProviderName => _inner.ProviderName;
            public Task<AiQueryResponse> QueryAsync(AiQueryRequest request, CancellationToken token)
                => AwaitRequestAsync(_inner.QueryAsync(request, token), token);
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
                AzureApiVersion = azureApiVersion,
                BearerEnvVarName = bearerEnvVarName
            };
            return providerKind switch
            {
                LlmProviderKind.Ollama => new OllamaLlmProvider(opts),
                LlmProviderKind.OpenAiCompatible => new OpenAiCompatibleLlmProvider(opts, new EnvCred(bearerEnvVarName)),
                LlmProviderKind.Gemini => new GeminiLlmProvider(opts, new EnvCred(bearerEnvVarName)),
                LlmProviderKind.Claude => new ClaudeLlmProvider(opts, new EnvCred(bearerEnvVarName)),
                LlmProviderKind.AzureOpenAi => new AzureOpenAiLlmProvider(opts, new EnvCred(bearerEnvVarName)),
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
