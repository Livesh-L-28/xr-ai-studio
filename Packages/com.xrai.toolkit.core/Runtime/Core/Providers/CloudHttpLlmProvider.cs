using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using XRAI.Toolkit.Runtime.Contracts;

namespace XRAI.Toolkit.Runtime.Providers
{
    /// <summary>
    /// Native Gemini GenerateContent, Anthropic Messages and Azure deployment chat HTTP execution.
    /// Credentials are supplied per request, never put in URLs, serialized assets or diagnostics.
    /// An injected HttpClient remains owned by its caller. Model support is deployment dependent.
    /// </summary>
    public abstract class CloudHttpLlmProvider : IStreamingAiProvider, ILlmModelDiscoveryProvider, ICapabilityAwareProvider
    {
        private static readonly HttpClient SharedClient = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
        private const int MaximumResponseCharacters = 8 * 1024 * 1024;
        private readonly LlmGenerationOptions _options;
        private readonly ICredentialProvider _credentials;
        private readonly HttpClient _client;
        private readonly LlmProviderKind _kind;
        public string ProviderName => _kind.ToString();
        public int LastTotalTokens { get; private set; }
        public ProviderCapabilities Capabilities { get; }

        protected CloudHttpLlmProvider(LlmProviderKind kind, LlmGenerationOptions options, ICredentialProvider credentials, HttpClient client)
        {
            _kind = kind;
            _options = options ?? throw new ArgumentNullException(nameof(options));
            _credentials = credentials;
            _client = client ?? SharedClient;
            Capabilities = new ProviderCapabilities { SupportsStreaming = true, SupportsVision = true,
                SupportsToolCalling = false, SupportsModelDiscovery = kind != LlmProviderKind.AzureOpenAi, IsLocalPrivacySafe = false };
        }

        public Task<AiQueryResponse> QueryAsync(AiQueryRequest request, CancellationToken cancellationToken)
            => ExecuteAsync(request, null, cancellationToken);
        public Task<AiQueryResponse> QueryStreamingAsync(AiQueryRequest request, Action<string> onTokenDelta, CancellationToken cancellationToken)
            => ExecuteAsync(request, onTokenDelta ?? throw new ArgumentNullException(nameof(onTokenDelta)), cancellationToken);

        private async Task<AiQueryResponse> ExecuteAsync(AiQueryRequest request, Action<string> onDelta, CancellationToken callerToken)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            var timer = Stopwatch.StartNew();
            LastTotalTokens = 0;
            _claudeInputTokens = 0;
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(callerToken))
            {
                deadline.CancelAfter(TimeSpan.FromSeconds(_options.TimeoutSeconds > 0 ? _options.TimeoutSeconds : 30));
                try
                {
                    deadline.Token.ThrowIfCancellationRequested();
                    if (string.IsNullOrWhiteSpace(_options.Model))
                        return Error(request, AiRequestStatus.Failed, "MISSING_MODEL", "A model or Azure deployment name is required.", timer);
                    string key = _credentials?.GetBearerToken();
                    if (string.IsNullOrWhiteSpace(key))
                        return Error(request, AiRequestStatus.Failed, "MISSING_CREDENTIAL", "Configure the provider credential environment variable.", timer);
                    using (var message = new HttpRequestMessage(HttpMethod.Post, BuildUrl(onDelta != null, false)))
                    {
                        ApplyHeaders(message, key);
                        message.Content = new StringContent(BuildPayload(request, onDelta != null).ToString(Formatting.None), Encoding.UTF8, "application/json");
                        using (var response = await _client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false))
                        {
                            if (!response.IsSuccessStatusCode)
                            {
                                int status = (int)response.StatusCode;
                                return Error(request, AiRequestStatus.Failed, "HTTP_" + status, "Provider returned HTTP " + status + ".", timer,
                                    status == 408 || status == 429 || status >= 500);
                            }
                            string answer;
                            using (var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                            using (deadline.Token.Register(() => stream.Dispose()))
                            using (var reader = new StreamReader(stream, Encoding.UTF8))
                            {
                                if (onDelta != null)
                                    answer = await ReadEventsAsync(reader, onDelta, deadline.Token).ConfigureAwait(false);
                                else
                                {
                                    var body = new StringBuilder();
                                    var buffer = new char[4096];
                                    int count;
                                    while ((count = await reader.ReadAsync(buffer, 0, buffer.Length).ConfigureAwait(false)) > 0)
                                    {
                                        deadline.Token.ThrowIfCancellationRequested();
                                        if (body.Length + count > MaximumResponseCharacters) throw new InvalidDataException();
                                        body.Append(buffer, 0, count);
                                    }
                                    var parsed = JObject.Parse(body.ToString());
                                    UpdateUsage(parsed);
                                    answer = ExtractText(parsed, false);
                                }
                            }
                            deadline.Token.ThrowIfCancellationRequested();
                            if (string.IsNullOrWhiteSpace(answer))
                                return Error(request, AiRequestStatus.ValidationFailed, "EMPTY_RESPONSE", "Provider returned no usable text (possibly content blocked or a tool-only response).", timer);
                            if (_options.StructuredJsonOutput)
                            {
                                // Prompt/native JSON mode is never treated as proof of valid JSON.
                                JToken.Parse(answer);
                            }
                            return new AiQueryResponse { ContractVersion = request.ContractVersion, RequestId = request.RequestId,
                                SessionId = request.SessionId, ContextId = request.Context?.ContextId, Status = AiRequestStatus.Succeeded,
                                Answer = answer, SpeechText = answer, ResponseOrigin = ProviderName, VerificationStatus = "llm_unverified",
                                BackendVerified = false, LatencyMs = timer.Elapsed.TotalMilliseconds };
                        }
                    }
                }
                catch (Exception) when (deadline.IsCancellationRequested)
                {
                    return callerToken.IsCancellationRequested
                        ? Error(request, AiRequestStatus.Cancelled, "REQUEST_CANCELLED", "Request was cancelled.", timer)
                        : Error(request, AiRequestStatus.TimedOut, "REQUEST_TIMEOUT", "Provider request exceeded its deadline.", timer, true);
                }
                catch (ArgumentException)
                {
                    return Error(request, AiRequestStatus.Failed, "INVALID_CONFIGURATION", "Use a valid HTTPS provider endpoint (HTTP is allowed only for loopback testing) with no user information, query or fragment.", timer);
                }
                catch (JsonException)
                {
                    return Error(request, AiRequestStatus.ValidationFailed, "INVALID_JSON", "Provider returned malformed JSON or violated structured JSON output.", timer);
                }
                catch (InvalidDataException)
                {
                    return Error(request, AiRequestStatus.ValidationFailed, "INVALID_RESPONSE", "Provider response exceeded its size limit or contained a stream error.", timer);
                }
                catch (Exception)
                {
                    // Exception messages can contain request URLs or credential-bearing proxy responses.
                    return Error(request, AiRequestStatus.Failed, "TRANSPORT_ERROR", "Provider transport failed. Check connectivity and endpoint configuration.", timer, true);
                }
            }
        }

        private Uri BuildUrl(bool streaming, bool discovery)
        {
            string endpoint = _options.EndpointUrl?.Trim().TrimEnd('/');
            if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttps && !(uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback)) ||
                !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
                throw new ArgumentException("Invalid endpoint.");
            string model = _options.Model?.Trim() ?? string.Empty;
            if (_kind == LlmProviderKind.Gemini)
            {
                if (model.StartsWith("models/", StringComparison.Ordinal)) model = model.Substring(7);
                return new Uri(endpoint + (discovery ? "/v1beta/models" : "/v1beta/models/" + Uri.EscapeDataString(model) +
                    (streaming ? ":streamGenerateContent?alt=sse" : ":generateContent")));
            }
            if (_kind == LlmProviderKind.Claude) return new Uri(endpoint + (discovery ? "/v1/models" : "/v1/messages"));
            return new Uri(endpoint + "/openai/deployments/" + Uri.EscapeDataString(model) +
                "/chat/completions?api-version=" + Uri.EscapeDataString(_options.AzureApiVersion ?? "2024-10-21"));
        }

        private void ApplyHeaders(HttpRequestMessage message, string key)
        {
            string header = _kind == LlmProviderKind.Gemini ? "x-goog-api-key" : _kind == LlmProviderKind.Claude ? "x-api-key" : "api-key";
            message.Headers.Add(header, key);
            if (_kind == LlmProviderKind.Claude) message.Headers.Add("anthropic-version", "2023-06-01");
        }

        private JObject BuildPayload(AiQueryRequest request, bool streaming)
        {
            string system = _options.SystemPrompt ?? string.Empty;
            if (_options.StructuredJsonOutput) system += "\nRespond with a single valid JSON value without Markdown fences.";
            var messages = new JArray();
            if (request.Context?.Properties != null && request.Context.Properties.TryGetValue("conversation_history", out string history) && !string.IsNullOrWhiteSpace(history))
            {
                // Invalid optional history is rejected rather than silently changing conversation semantics.
                foreach (var turn in JArray.Parse(history))
                {
                    string role = (turn["role"] ?? turn["Role"])?.ToString();
                    string content = (turn["content"] ?? turn["Content"])?.ToString();
                    if ((role == "user" || role == "assistant") && !string.IsNullOrWhiteSpace(content))
                        messages.Add(new JObject { ["role"] = role, ["content"] = content });
                }
            }
            string user = request.Question ?? string.Empty;
            string image = null;
            var context = new JObject();
            if (request.Context?.Properties != null)
                foreach (var item in request.Context.Properties)
                {
                    if (item.Key == "image_base64") image = item.Value;
                    else if (item.Key != "conversation_history") context[item.Key] = item.Value;
                }
            if (context.Count > 0) user += "\n\nXR Context:\n" + context.ToString(Formatting.None);
            int maximum = _options.MaxTokens > 0 ? _options.MaxTokens : 512;
            if (_kind == LlmProviderKind.Gemini)
            {
                var contents = new JArray();
                foreach (var turn in messages)
                    contents.Add(new JObject { ["role"] = turn["role"].ToString() == "assistant" ? "model" : "user",
                        ["parts"] = new JArray(new JObject { ["text"] = turn["content"] }) });
                var parts = new JArray(new JObject { ["text"] = user });
                if (!string.IsNullOrWhiteSpace(image)) parts.Add(new JObject { ["inlineData"] = new JObject { ["mimeType"] = "image/png", ["data"] = image } });
                contents.Add(new JObject { ["role"] = "user", ["parts"] = parts });
                var config = new JObject { ["temperature"] = _options.Temperature, ["topP"] = _options.TopP, ["maxOutputTokens"] = maximum };
                if (_options.TopK > 0) config["topK"] = _options.TopK;
                if (_options.StopSequences?.Length > 0) config["stopSequences"] = new JArray(_options.StopSequences);
                if (_options.StructuredJsonOutput) config["responseMimeType"] = "application/json";
                return new JObject { ["contents"] = contents, ["systemInstruction"] = new JObject { ["parts"] = new JArray(new JObject { ["text"] = system }) }, ["generationConfig"] = config };
            }
            if (_kind == LlmProviderKind.Claude)
            {
                var content = new JArray(new JObject { ["type"] = "text", ["text"] = user });
                if (!string.IsNullOrWhiteSpace(image)) content.Add(new JObject { ["type"] = "image", ["source"] = new JObject { ["type"] = "base64", ["media_type"] = "image/png", ["data"] = image } });
                messages.Add(new JObject { ["role"] = "user", ["content"] = content });
                var body = new JObject { ["model"] = _options.Model, ["messages"] = messages, ["system"] = system,
                    ["max_tokens"] = maximum, ["temperature"] = _options.Temperature, ["stream"] = streaming };
                if (_options.StopSequences?.Length > 0) body["stop_sequences"] = new JArray(_options.StopSequences);
                return body;
            }
            messages.Insert(0, new JObject { ["role"] = "system", ["content"] = system });
            JToken azureContent = user;
            if (!string.IsNullOrWhiteSpace(image)) azureContent = new JArray(new JObject { ["type"] = "text", ["text"] = user },
                new JObject { ["type"] = "image_url", ["image_url"] = new JObject { ["url"] = "data:image/png;base64," + image } });
            messages.Add(new JObject { ["role"] = "user", ["content"] = azureContent });
            var azure = new JObject { ["messages"] = messages, ["temperature"] = _options.Temperature, ["top_p"] = _options.TopP, ["max_tokens"] = maximum, ["stream"] = streaming };
            if (_options.Seed >= 0) azure["seed"] = _options.Seed;
            if (_options.StopSequences?.Length > 0) azure["stop"] = new JArray(_options.StopSequences);
            if (_options.StructuredJsonOutput) azure["response_format"] = new JObject { ["type"] = "json_object" };
            if (streaming) azure["stream_options"] = new JObject { ["include_usage"] = true };
            return azure;
        }

        private async Task<string> ReadEventsAsync(StreamReader reader, Action<string> onDelta, CancellationToken token)
        {
            var result = new StringBuilder();
            var eventData = new StringBuilder();
            bool terminal = false;
            int received = 0;
            while (true)
            {
                token.ThrowIfCancellationRequested();
                string line = await reader.ReadLineAsync().ConfigureAwait(false);
                if (line != null)
                {
                    received += line.Length;
                    if (received > MaximumResponseCharacters) throw new InvalidDataException();
                }
                if (line == null || line.Length == 0)
                {
                    if (eventData.Length > 0)
                    {
                        string data = eventData.ToString();
                        eventData.Clear();
                        if (data.Trim() == "[DONE]") { terminal = true; break; }
                        var parsed = JObject.Parse(data);
                        if (parsed["error"] != null || parsed["type"]?.ToString() == "error") throw new InvalidDataException();
                        UpdateUsage(parsed);
                        string text = ExtractText(parsed, true);
                        if (!string.IsNullOrEmpty(text)) { result.Append(text); onDelta(text); }
                        if (_kind == LlmProviderKind.Gemini && parsed.SelectToken("candidates[0].finishReason") != null) terminal = true;
                        if (_kind == LlmProviderKind.Claude && parsed["type"]?.ToString() == "message_stop") { terminal = true; break; }
                        if (_kind == LlmProviderKind.AzureOpenAi && parsed.SelectToken("choices[0].finish_reason")?.Type == JTokenType.String) terminal = true;
                    }
                    if (line == null) break;
                }
                else if (line.StartsWith("data:", StringComparison.Ordinal))
                {
                    if (eventData.Length > 0) eventData.Append('\n');
                    eventData.Append(line.Substring(5).TrimStart());
                }
            }
            // A disconnected partial stream must not be reported as a successful answer.
            if (!terminal) throw new InvalidDataException();
            return result.ToString();
        }

        private string ExtractText(JObject response, bool streaming)
        {
            var text = new StringBuilder();
            if (_kind == LlmProviderKind.Gemini)
            {
                if (response.SelectToken("candidates[0].content.parts") is JArray parts)
                    foreach (var part in parts)
                        if (part["thought"]?.Value<bool>() != true) text.Append(part["text"]?.ToString());
            }
            else if (_kind == LlmProviderKind.Claude)
            {
                if (streaming)
                {
                    if (response["type"]?.ToString() == "content_block_delta" && response["delta"]?["type"]?.ToString() == "text_delta")
                        text.Append(response["delta"]?["text"]?.ToString());
                    else if (response["type"]?.ToString() == "content_block_start" && response["content_block"]?["type"]?.ToString() == "text")
                        text.Append(response["content_block"]?["text"]?.ToString());
                }
                else if (response["content"] is JArray blocks)
                    foreach (var block in blocks) if (block["type"]?.ToString() == "text") text.Append(block["text"]?.ToString());
            }
            else text.Append(response.SelectToken(streaming ? "choices[0].delta.content" : "choices[0].message.content")?.ToString());
            return text.ToString();
        }

        private void UpdateUsage(JObject response)
        {
            if (_kind == LlmProviderKind.Gemini) LastTotalTokens = response.SelectToken("usageMetadata.totalTokenCount")?.Value<int>() ?? LastTotalTokens;
            else if (_kind == LlmProviderKind.AzureOpenAi) LastTotalTokens = response.SelectToken("usage.total_tokens")?.Value<int>() ?? LastTotalTokens;
            else
            {
                var usage = response["usage"] ?? response["message"]?["usage"];
                if (usage != null)
                {
                    int input = usage["input_tokens"]?.Value<int>() ?? _claudeInputTokens;
                    int output = usage["output_tokens"]?.Value<int>() ?? 0;
                    _claudeInputTokens = input;
                    LastTotalTokens = input + output;
                }
            }
        }
        private int _claudeInputTokens;

        public async Task<LlmModelDiscoveryResult> DiscoverModelsAsync(CancellationToken cancellationToken = default)
        {
            if (!Capabilities.SupportsModelDiscovery) return new LlmModelDiscoveryResult { ErrorMessage = "Azure deployment discovery requires the separately authorized Azure management API; configure the deployment name explicitly." };
            var timer = Stopwatch.StartNew();
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                deadline.CancelAfter(TimeSpan.FromSeconds(_options.TimeoutSeconds > 0 ? _options.TimeoutSeconds : 30));
                try
                {
                    string key = _credentials?.GetBearerToken();
                    if (string.IsNullOrWhiteSpace(key)) return new LlmModelDiscoveryResult { ErrorMessage = "Configure the provider credential environment variable." };
                    using (var message = new HttpRequestMessage(HttpMethod.Get, BuildUrl(false, true)))
                    {
                        ApplyHeaders(message, key);
                        using (var response = await _client.SendAsync(message, deadline.Token).ConfigureAwait(false))
                        {
                            if (!response.IsSuccessStatusCode) return new LlmModelDiscoveryResult { ErrorMessage = "Model discovery returned HTTP " + (int)response.StatusCode + "." };
                            string body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                            if (body.Length > MaximumResponseCharacters) throw new InvalidDataException();
                            var parsed = JObject.Parse(body);
                            var models = new List<string>();
                            if (parsed[_kind == LlmProviderKind.Gemini ? "models" : "data"] is JArray entries)
                                foreach (var entry in entries)
                                {
                                    string name = entry[_kind == LlmProviderKind.Gemini ? "name" : "id"]?.ToString();
                                    if (_kind == LlmProviderKind.Gemini && entry["supportedGenerationMethods"] is JArray methods &&
                                        !methods.ToString().Contains("generateContent")) continue;
                                    if (!string.IsNullOrWhiteSpace(name)) models.Add(name.StartsWith("models/", StringComparison.Ordinal) ? name.Substring(7) : name);
                                }
                            return new LlmModelDiscoveryResult { Success = true, Models = models, LatencyMs = timer.Elapsed.TotalMilliseconds };
                        }
                    }
                }
                catch (Exception) { return new LlmModelDiscoveryResult { ErrorMessage = deadline.IsCancellationRequested ? "Model discovery cancelled or timed out." : "Model discovery failed; check endpoint, credentials and response format.", LatencyMs = timer.Elapsed.TotalMilliseconds }; }
            }
        }

        private AiQueryResponse Error(AiQueryRequest request, AiRequestStatus status, string code, string message, Stopwatch timer, bool retryable = false)
            => new AiQueryResponse { ContractVersion = request.ContractVersion, RequestId = request.RequestId, SessionId = request.SessionId,
                ContextId = request.Context?.ContextId, Status = status, ResponseOrigin = ProviderName, BackendVerified = false,
                VerificationStatus = "unverified", LatencyMs = timer.Elapsed.TotalMilliseconds,
                Error = new AiError { Code = code, Message = message, IsRetryable = retryable } };
    }

    public sealed class GeminiLlmProvider : CloudHttpLlmProvider
    {
        public GeminiLlmProvider(LlmGenerationOptions options, ICredentialProvider credentials, HttpClient client = null)
            : base(LlmProviderKind.Gemini, options, credentials, client) { }
    }
    public sealed class ClaudeLlmProvider : CloudHttpLlmProvider
    {
        public ClaudeLlmProvider(LlmGenerationOptions options, ICredentialProvider credentials, HttpClient client = null)
            : base(LlmProviderKind.Claude, options, credentials, client) { }
    }
    public sealed class AzureOpenAiLlmProvider : CloudHttpLlmProvider
    {
        public AzureOpenAiLlmProvider(LlmGenerationOptions options, ICredentialProvider credentials, HttpClient client = null)
            : base(LlmProviderKind.AzureOpenAi, options, credentials, client) { }
    }
}
