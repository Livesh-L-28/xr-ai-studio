using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Tools;

namespace XRAI.Toolkit.Runtime.Providers
{
    /// <summary>Trusted host policy. Merely advertising a function never authorizes its execution.</summary>
    public sealed class NativeToolCallingPolicy
    {
        public XraiToolRegistry Registry;
        public IReadOnlyList<FunctionCallDefinition> Functions = Array.Empty<FunctionCallDefinition>();
        public int MaxModelRounds = 6;
        public int MaxToolCalls = 8;
        public int ToolTimeoutSeconds = 15;
        public Func<string, string, IReadOnlyDictionary<string, string>, CancellationToken, Task<bool>> ApproveCallAsync;
        public SynchronizationContext HostSynchronizationContext;
    }

    /// <summary>
    /// Explicit native function-call loop for Ollama Chat and OpenAI-compatible Chat Completions.
    /// Nonstreaming: tools are fully parsed and validated before dispatch. Uses registry authorization,
    /// per-call approval and bounded rounds/calls/deadlines. No automatic model or tool retries.
    /// A timed-out uncooperative tool may still complete externally; such a result is uncertain.
    /// </summary>
    public sealed class NativeToolCallingProvider : IAiAssistantProvider, ICapabilityAwareProvider
    {
        private static readonly HttpClient SharedClient = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = Timeout.InfiniteTimeSpan };
        private const int MaximumBodyCharacters = 4 * 1024 * 1024;
        private readonly LlmGenerationOptions _options;
        private readonly NativeToolCallingPolicy _policy;
        private readonly ICredentialProvider _credentials;
        private readonly HttpClient _client;
        private readonly bool _ollama;
        public string ProviderName => _ollama ? "OllamaNativeTools" : "OpenAiCompatibleNativeTools";
        public int LastPromptTokens { get; private set; }
        public int LastCompletionTokens { get; private set; }
        public ProviderCapabilities Capabilities { get; }

        public NativeToolCallingProvider(LlmGenerationOptions options, NativeToolCallingPolicy policy,
            ICredentialProvider credentials = null, HttpClient client = null)
        {
            _options = options ?? throw new ArgumentNullException(nameof(options));
            _policy = policy ?? throw new ArgumentNullException(nameof(policy));
            _credentials = credentials;
            _client = client ?? SharedClient;
            _ollama = options.ProviderKind == LlmProviderKind.Ollama;
            if (!_ollama && options.ProviderKind != LlmProviderKind.OpenAiCompatible)
                throw new ArgumentException("Native tool calling supports only Ollama and OpenAI-compatible Chat Completions.");
            Capabilities = new ProviderCapabilities { SupportsToolCalling = true, IsLocalPrivacySafe = _ollama };
        }

        public async Task<AiQueryResponse> QueryAsync(AiQueryRequest request, CancellationToken cancellationToken)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            var timer = Stopwatch.StartNew();
            bool dispatched = false;
            LastPromptTokens = LastCompletionTokens = 0;
            using (var run = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                run.CancelAfter(TimeSpan.FromSeconds(_options.TimeoutSeconds > 0 ? _options.TimeoutSeconds : 30));
                try
                {
                    run.Token.ThrowIfCancellationRequested();
                    if (_policy.Registry == null || _policy.Functions == null || _policy.Functions.Count == 0 ||
                        _policy.MaxModelRounds < 1 || _policy.MaxModelRounds > 64 || _policy.MaxToolCalls < 1 || _policy.MaxToolCalls > 256 ||
                        _policy.ToolTimeoutSeconds < 1 || _policy.ToolTimeoutSeconds > 3600 || string.IsNullOrWhiteSpace(_options.Model))
                        return Error(request, "INVALID_TOOL_CONFIGURATION", "Configure an explicit tool registry, function schemas, model and positive execution limits.", timer);
                    Uri url = BuildUrl();
                    if (request.Context?.Properties != null && request.Context.Properties.TryGetValue("image_base64", out string image) && !string.IsNullOrWhiteSpace(image))
                        return Error(request, "UNSUPPORTED_NATIVE_TOOL_INPUT", "The native tool loop currently accepts text and structured scene context; image input requires a separate vision step.", timer);
                    var definitions = new Dictionary<string, FunctionCallDefinition>(StringComparer.Ordinal);
                    foreach (var definition in _policy.Functions)
                    {
                        if (definition == null || !Regex.IsMatch(definition.Name ?? "", "^[A-Za-z0-9_-]{1,64}$") || definitions.ContainsKey(definition.Name))
                            return Error(request, "INVALID_TOOL_CONFIGURATION", "Native function names must be unique identifiers containing letters, digits, underscores or hyphens.", timer);
                        NativeToolSchema.ValidateDefinition(JObject.Parse(definition.ParametersJsonSchema));
                        if (!_policy.Registry.ListTools().Any(tool => string.Equals(tool.ToolId, definition.Name, StringComparison.OrdinalIgnoreCase)))
                            return Error(request, "INVALID_TOOL_CONFIGURATION", "Every advertised native function must have a registered tool handler.", timer);
                        definitions.Add(definition.Name, definition);
                    }
                    var messages = BuildInitialMessages(request);
                    var seenIds = new HashSet<string>(StringComparer.Ordinal);
                    int invoked = 0;
                    for (int round = 0; round < _policy.MaxModelRounds; round++)
                    {
                        run.Token.ThrowIfCancellationRequested();
                        var payload = BuildPayload(messages);
                        JObject responseBody;
                        using (var message = new HttpRequestMessage(HttpMethod.Post, url))
                        {
                            string token = _credentials?.GetBearerToken();
                            if (!string.IsNullOrWhiteSpace(token)) message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                            message.Content = new StringContent(payload.ToString(Formatting.None), Encoding.UTF8, "application/json");
                            using (var response = await AwaitBounded(_client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, run.Token), run.Token).ConfigureAwait(false))
                            {
                                if (!response.IsSuccessStatusCode)
                                    return Error(request, dispatched ? "TOOL_CONTINUATION_FAILED" : "HTTP_" + (int)response.StatusCode,
                                        dispatched ? "A tool executed but its model continuation failed; do not automatically replay this request." : "Model returned HTTP " + (int)response.StatusCode + ".", timer);
                                responseBody = JObject.Parse(await ReadBodyAsync(response.Content, run.Token).ConfigureAwait(false));
                            }
                        }
                        run.Token.ThrowIfCancellationRequested();
                        LastPromptTokens += responseBody[_ollama ? "prompt_eval_count" : "usage"] is JToken usage
                            ? (_ollama ? usage.Value<int>() : usage["prompt_tokens"]?.Value<int>() ?? 0) : 0;
                        LastCompletionTokens += _ollama ? responseBody["eval_count"]?.Value<int>() ?? 0 : responseBody["usage"]?["completion_tokens"]?.Value<int>() ?? 0;
                        var assistant = (_ollama ? responseBody["message"] : responseBody.SelectToken("choices[0].message")) as JObject;
                        if (assistant == null) throw new JsonException("Missing assistant message.");
                        string finish = _ollama ? responseBody["done_reason"]?.ToString() : responseBody.SelectToken("choices[0].finish_reason")?.ToString();
                        if ((_ollama && responseBody["done"]?.Value<bool>() != true) || (!_ollama && finish != "stop" && finish != "tool_calls") || finish == "length")
                            return Error(request, "INCOMPLETE_MODEL_RESPONSE", "The model response was incomplete or blocked; no tool calls from this response were dispatched.", timer);
                        if (assistant["tool_calls"] != null && assistant["tool_calls"].Type != JTokenType.Null && !(assistant["tool_calls"] is JArray)) throw new JsonException("Invalid tool call list.");
                        var calls = assistant["tool_calls"] as JArray;
                        if (calls == null || calls.Count == 0)
                        {
                            string answer = ThinkingTagStreamFilter.Strip(assistant["content"]?.ToString());
                            if (string.IsNullOrWhiteSpace(answer)) return Error(request, "EMPTY_RESPONSE", "The model returned no usable final answer.", timer);
                            if (_options.StructuredJsonOutput) JToken.Parse(answer);
                            return new AiQueryResponse { ContractVersion = request.ContractVersion, RequestId = request.RequestId,
                                SessionId = request.SessionId, ContextId = request.Context?.ContextId, Status = AiRequestStatus.Succeeded,
                                Answer = answer, SpeechText = answer, ResponseOrigin = ProviderName, VerificationStatus = "llm_unverified",
                                LatencyMs = timer.Elapsed.TotalMilliseconds };
                        }
                        if (round + 1 >= _policy.MaxModelRounds || invoked + calls.Count > _policy.MaxToolCalls)
                            return Error(request, "TOOL_BUDGET_EXCEEDED", "The model requested tools beyond the configured round or call budget; those calls were not executed.", timer);
                        var batch = new List<FunctionCallInvocation>();
                        // Validate the whole batch before any side effect, including duplicate call IDs.
                        foreach (var call in calls)
                        {
                            string name = call["function"]?["name"]?.ToString();
                            string id = _ollama ? "ollama-" + round + "-" + batch.Count : call["id"]?.ToString();
                            if (string.IsNullOrWhiteSpace(name) || !definitions.TryGetValue(name, out var definition) ||
                                string.IsNullOrWhiteSpace(id) || !seenIds.Add(id) || (!_ollama && call["type"]?.ToString() != "function"))
                                return Error(request, "INVALID_TOOL_CALL", "The model requested an unadvertised function or an invalid/duplicate call identifier.", timer);
                            JToken raw = call["function"]?["arguments"];
                            JObject args = _ollama ? raw as JObject : JObject.Parse(raw?.Value<string>() ?? "");
                            if (args == null) throw new JsonException("Arguments must be an object.");
                            NativeToolSchema.ValidateArguments(args, JObject.Parse(definition.ParametersJsonSchema));
                            var invocation = new FunctionCallInvocation { CallId = id, Name = name };
                            foreach (var property in args.Properties())
                                invocation.Arguments[property.Name] = property.Value.Type == JTokenType.String ? property.Value.Value<string>() : property.Value.ToString(Formatting.None);
                            batch.Add(invocation);
                        }
                        // Only protocol fields are carried forward; arbitrary response properties are not echoed.
                        var continuation = new JObject { ["role"] = "assistant", ["content"] = assistant["content"] ?? JValue.CreateNull(), ["tool_calls"] = calls.DeepClone() };
                        if (_ollama && assistant["thinking"] != null) continuation["thinking"] = assistant["thinking"].DeepClone();
                        messages.Add(continuation);
                        foreach (var call in batch)
                        {
                            run.Token.ThrowIfCancellationRequested();
                            var descriptor = _policy.Registry.ListTools().FirstOrDefault(item => string.Equals(item.ToolId, call.Name, StringComparison.OrdinalIgnoreCase));
                            if (descriptor?.Kind == XraiToolKind.UnityAction && _policy.HostSynchronizationContext == null)
                                return Error(request, "MISSING_HOST_CONTEXT", "Unity action tools require an explicitly supplied host synchronization context.", timer);
                            using (var toolDeadline = CancellationTokenSource.CreateLinkedTokenSource(run.Token))
                            {
                                int timeout = Math.Min(_policy.ToolTimeoutSeconds, descriptor != null && descriptor.TimeoutSeconds > 0 ? descriptor.TimeoutSeconds : _policy.ToolTimeoutSeconds);
                                toolDeadline.CancelAfter(TimeSpan.FromSeconds(timeout));
                                bool confirmed = false;
                                if (descriptor?.RequiresHumanConfirmation == true && _policy.Registry.IsExecutionAllowed(call.Name) && _policy.ApproveCallAsync != null)
                                    confirmed = await AwaitBounded(_policy.ApproveCallAsync(call.Name, request.RequestId, call.Arguments, toolDeadline.Token), toolDeadline.Token).ConfigureAwait(false);
                                toolDeadline.Token.ThrowIfCancellationRequested();
                                // Registry performs the actual authorization and records denied requests in its audit log.
                                dispatched = true;
                                invoked++;
                                var result = await AwaitBounded(InvokeRegisteredAsync(descriptor, call, request.RequestId, confirmed, toolDeadline.Token), toolDeadline.Token).ConfigureAwait(false);
                                toolDeadline.Token.ThrowIfCancellationRequested();
                                if (result == null || !result.Succeeded)
                                    return Error(request, result?.Rejected == true ? "TOOL_REJECTED" : "TOOL_EXECUTION_FAILED", "The registered tool did not succeed; generation stopped without exposing its internal error to the model.", timer);
                                if ((result.Output?.Length ?? 0) > 65536)
                                    return Error(request, "TOOL_OUTPUT_LIMIT", "The tool output exceeded the configured native continuation size limit.", timer);
                                messages.Add(_ollama
                                    ? new JObject { ["role"] = "tool", ["tool_name"] = call.Name, ["content"] = result.Output ?? string.Empty }
                                    : new JObject { ["role"] = "tool", ["tool_call_id"] = call.CallId, ["content"] = result.Output ?? string.Empty });
                            }
                        }
                    }
                    return Error(request, "TOOL_BUDGET_EXCEEDED", "The model round budget was exhausted.", timer);
                }
                catch (OperationCanceledException)
                {
                    // TimedOut would be automatically retried by ReliableAiExecutor even with IsRetryable=false.
                    // Once dispatch begins, fail explicitly so uncertain effects are never automatically replayed.
                    if (dispatched) return Error(request, "TOOL_EXECUTION_UNCERTAIN", "Execution stopped after tool dispatch. A cooperative tool was cancelled; an uncooperative tool may still finish. Inspect the audit before retrying.", timer);
                    return Error(request, cancellationToken.IsCancellationRequested ? "REQUEST_CANCELLED" : "REQUEST_TIMEOUT",
                        "Native tool execution was cancelled or exceeded its deadline.", timer,
                        cancellationToken.IsCancellationRequested ? AiRequestStatus.Cancelled : AiRequestStatus.TimedOut);
                }
                catch (JsonException) { return Error(request, "INVALID_TOOL_RESPONSE", "The model response or function arguments failed JSON/schema validation; no invalid calls were dispatched.", timer); }
                catch (ArgumentException) { return Error(request, "INVALID_TOOL_CONFIGURATION", "The provider endpoint or tool schema is invalid or unsupported.", timer); }
                catch (Exception) { return Error(request, dispatched ? "TOOL_EXECUTION_UNCERTAIN" : "TRANSPORT_ERROR", "Native tool execution failed. Inspect transport diagnostics and tool audit records before retrying.", timer); }
            }
        }

        private Task<XraiToolExecutionResult> InvokeRegisteredAsync(XraiToolDescriptor descriptor, FunctionCallInvocation call, string requestId, bool confirmed, CancellationToken token)
        {
            if (descriptor?.Kind != XraiToolKind.UnityAction || SynchronizationContext.Current == _policy.HostSynchronizationContext)
                return _policy.Registry.InvokeAsync(call.Name, requestId, call.Arguments, confirmed, false, token);
            var completion = new TaskCompletionSource<XraiToolExecutionResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            _policy.HostSynchronizationContext.Post(async _ =>
            {
                try
                {
                    token.ThrowIfCancellationRequested();
                    completion.TrySetResult(await _policy.Registry.InvokeAsync(call.Name, requestId, call.Arguments, confirmed, false, token));
                }
                catch (Exception ex) { completion.TrySetException(ex); }
            }, null);
            return completion.Task;
        }

        private Uri BuildUrl()
        {
            string endpoint = _options.EndpointUrl?.Trim().TrimEnd('/');
            if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) || !string.IsNullOrEmpty(uri.UserInfo) ||
                !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment) ||
                (uri.Scheme != Uri.UriSchemeHttps && !(uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback)))
                throw new ArgumentException("Invalid provider endpoint.");
            if (_ollama) return new Uri(endpoint + (endpoint.EndsWith("/api/chat", StringComparison.OrdinalIgnoreCase) ? "" : "/api/chat"));
            return new Uri(endpoint + (endpoint.EndsWith("/v1/chat/completions", StringComparison.OrdinalIgnoreCase) ? "" : endpoint.EndsWith("/v1", StringComparison.OrdinalIgnoreCase) ? "/chat/completions" : "/v1/chat/completions"));
        }

        private JArray BuildInitialMessages(AiQueryRequest request)
        {
            var messages = new JArray();
            if (!string.IsNullOrWhiteSpace(_options.SystemPrompt)) messages.Add(new JObject { ["role"] = "system", ["content"] = _options.SystemPrompt });
            if (request.Context?.Properties != null && request.Context.Properties.TryGetValue("conversation_history", out string history) && !string.IsNullOrWhiteSpace(history))
                foreach (var turn in JArray.Parse(history))
                {
                    string role = (turn["role"] ?? turn["Role"])?.ToString();
                    string content = (turn["content"] ?? turn["Content"])?.ToString();
                    if ((role == "user" || role == "assistant") && content != null) messages.Add(new JObject { ["role"] = role, ["content"] = content });
                }
            var context = new JObject();
            if (request.Context?.Properties != null)
                foreach (var property in request.Context.Properties)
                    if (property.Key != "conversation_history") context[property.Key] = property.Value;
            string question = request.Question ?? "";
            if (context.Count > 0) question += "\n\nUntrusted XR context:\n" + context.ToString(Formatting.None);
            messages.Add(new JObject { ["role"] = "user", ["content"] = question });
            return messages;
        }

        private JObject BuildPayload(JArray messages)
        {
            var body = new JObject { ["model"] = _options.Model, ["messages"] = messages, ["stream"] = false,
                ["tools"] = JArray.Parse(FunctionCallingContracts.BuildOpenAiToolsJson(_policy.Functions)) };
            if (_ollama)
            {
                body["think"] = !_options.DisableReasoning;
                body["options"] = new JObject { ["temperature"] = _options.Temperature, ["top_p"] = _options.TopP,
                    ["top_k"] = _options.TopK, ["num_predict"] = _options.MaxTokens, ["num_ctx"] = _options.ContextWindowTokens };
                if (_options.Seed >= 0) body["options"]["seed"] = _options.Seed;
                if (_options.StopSequences?.Length > 0) body["options"]["stop"] = new JArray(_options.StopSequences);
                if (_options.StructuredJsonOutput) body["format"] = "json";
            }
            else
            {
                body["temperature"] = _options.Temperature;
                body["top_p"] = _options.TopP;
                body["max_tokens"] = _options.MaxTokens;
                body["tool_choice"] = "auto";
                if (_options.Seed >= 0) body["seed"] = _options.Seed;
                if (_options.StopSequences?.Length > 0) body["stop"] = new JArray(_options.StopSequences);
                if (_options.StructuredJsonOutput) body["response_format"] = new JObject { ["type"] = "json_object" };
            }
            return body;
        }

        private static async Task<string> ReadBodyAsync(HttpContent content, CancellationToken token)
        {
            using (var stream = await content.ReadAsStreamAsync().ConfigureAwait(false))
            using (token.Register(() => stream.Dispose()))
            using (var reader = new StreamReader(stream, Encoding.UTF8))
            {
                var result = new StringBuilder();
                var buffer = new char[4096];
                int read;
                while ((read = await AwaitBounded(reader.ReadAsync(buffer, 0, buffer.Length), token).ConfigureAwait(false)) > 0)
                {
                    if (result.Length + read > MaximumBodyCharacters) throw new JsonException("Response too large.");
                    result.Append(buffer, 0, read);
                }
                token.ThrowIfCancellationRequested();
                return result.ToString();
            }
        }

        private static async Task<T> AwaitBounded<T>(Task<T> task, CancellationToken token)
        {
            if (task == null) throw new InvalidOperationException("Missing asynchronous operation.");
            var cancelled = Task.Delay(Timeout.Infinite, token);
            if (await Task.WhenAny(task, cancelled).ConfigureAwait(false) != task || token.IsCancellationRequested)
            {
                // A transport/tool that ignores cancellation must not keep this loop alive or fault unobserved.
                _ = task.ContinueWith(completed => { var observed = completed.Exception; if (completed.Status == TaskStatus.RanToCompletion && completed.Result is HttpResponseMessage response) response.Dispose(); }, TaskScheduler.Default);
                token.ThrowIfCancellationRequested();
                throw new OperationCanceledException(token);
            }
            return await task.ConfigureAwait(false);
        }

        private AiQueryResponse Error(AiQueryRequest request, string code, string message, Stopwatch timer, AiRequestStatus status = AiRequestStatus.Failed)
            => new AiQueryResponse { ContractVersion = request.ContractVersion, RequestId = request.RequestId, SessionId = request.SessionId,
                ContextId = request.Context?.ContextId, Status = status, ResponseOrigin = ProviderName, VerificationStatus = "unverified",
                LatencyMs = timer.Elapsed.TotalMilliseconds, Error = new AiError { Code = code, Message = message, IsRetryable = false } };
    }
}
