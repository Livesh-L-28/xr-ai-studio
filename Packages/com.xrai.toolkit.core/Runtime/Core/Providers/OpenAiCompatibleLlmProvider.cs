using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using XRAI.Toolkit.Runtime.Contracts;

namespace XRAI.Toolkit.Runtime.Providers
{
    /// <summary>
    /// OpenAI-compatible LLM adapter (/v1/models and /v1/chat/completions) for OpenAI, vLLM, LM Studio, etc.
    /// Reads bearer tokens via ICredentialProvider; never embeds credentials in assets.
    /// </summary>
    public sealed class OpenAiCompatibleLlmProvider : IStreamingAiProvider, ILlmModelDiscoveryProvider, ICapabilityAwareProvider
    {
        private static readonly HttpClient SharedClient = new HttpClient();
        private readonly LlmGenerationOptions _options;
        private readonly ICredentialProvider _credentialProvider;

        public string ProviderName => "OpenAiCompatibleLlmProvider";
        public int LastTotalTokens { get; private set; }
        public ProviderCapabilities Capabilities { get; } = new ProviderCapabilities
        {
            SupportsStreaming = true,
            SupportsVision = true,
            SupportsToolCalling = true,
            SupportsModelDiscovery = true,
            IsLocalPrivacySafe = false
        };

        public OpenAiCompatibleLlmProvider(LlmGenerationOptions options, ICredentialProvider credentialProvider = null)
        {
            _options = options ?? throw new ArgumentNullException(nameof(options));
            _credentialProvider = credentialProvider;
        }

        public async Task<LlmModelDiscoveryResult> DiscoverModelsAsync(CancellationToken cancellationToken = default)
        {
            var res = new LlmModelDiscoveryResult();
            if (!TryBuildUrl(_options.EndpointUrl, "/v1/models", out string url, out string err))
            {
                res.ErrorMessage = err;
                return res;
            }

            var sw = Stopwatch.StartNew();
            using (var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                cts.CancelAfter(TimeSpan.FromSeconds(_options.TimeoutSeconds > 0 ? _options.TimeoutSeconds : 10f));
                try
                {
                    using (var reqMsg = new HttpRequestMessage(HttpMethod.Get, url))
                    {
                        ApplyAuth(reqMsg);
                        using (HttpResponseMessage resp = await SharedClient.SendAsync(reqMsg, cts.Token).ConfigureAwait(false))
                        {
                            string body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                            sw.Stop();
                            res.LatencyMs = sw.Elapsed.TotalMilliseconds;
                            if (!resp.IsSuccessStatusCode)
                            {
                                res.ErrorMessage = $"GET /v1/models returned HTTP {(int)resp.StatusCode}";
                                return res;
                            }
                            JObject obj = JObject.Parse(body);
                            if (obj["data"] is JArray data)
                            {
                                foreach (JToken m in data)
                                {
                                    string id = m?["id"]?.ToString();
                                    if (!string.IsNullOrWhiteSpace(id)) res.Models.Add(id);
                                }
                            }
                            res.Success = true;
                            return res;
                        }
                    }
                }
                catch (Exception ex)
                {
                    sw.Stop();
                    res.LatencyMs = sw.Elapsed.TotalMilliseconds;
                    res.ErrorMessage = ex.Message;
                    return res;
                }
            }
        }

        public Task<AiQueryResponse> QueryAsync(AiQueryRequest request, CancellationToken cancellationToken)
            => QueryInternalAsync(request, null, cancellationToken);

        public Task<AiQueryResponse> QueryStreamingAsync(AiQueryRequest request, Action<string> onTokenDelta, CancellationToken cancellationToken)
            => QueryInternalAsync(request, onTokenDelta, cancellationToken);

        private async Task<AiQueryResponse> QueryInternalAsync(AiQueryRequest request, Action<string> onTokenDelta, CancellationToken cancellationToken)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));

            if (!TryBuildUrl(_options.EndpointUrl, "/v1/chat/completions", out string url, out string err))
            {
                return BuildError(request, AiRequestStatus.Failed, "INVALID_URL", err, 0);
            }
            if (string.IsNullOrWhiteSpace(_options.Model))
            {
                return BuildError(request, AiRequestStatus.Failed, "MISSING_MODEL", "Model identifier is required.", 0);
            }

            var messages = new List<object>();
            if (!string.IsNullOrWhiteSpace(_options.SystemPrompt))
            {
                messages.Add(new { role = "system", content = _options.SystemPrompt });
            }

            if (request.Context?.Properties != null &&
                request.Context.Properties.TryGetValue("conversation_history", out string histJson) &&
                !string.IsNullOrWhiteSpace(histJson))
            {
                try
                {
                    var turns = JArray.Parse(histJson);
                    foreach (JToken t in turns)
                    {
                        string r = t?["Role"]?.ToString() ?? t?["role"]?.ToString() ?? "user";
                        string c = t?["Content"]?.ToString() ?? t?["content"]?.ToString();
                        if (!string.IsNullOrWhiteSpace(c)) messages.Add(new { role = r, content = c });
                    }
                }
                catch { /* ignore malformed optional history */ }
            }

            string userContent = request.Question ?? string.Empty;
            if (request.Context != null && request.Context.Properties != null && request.Context.Properties.Count > 0)
            {
                userContent += "\n\nXR Context:\n" + JsonConvert.SerializeObject(request.Context.Properties);
            }
            if (request.Context?.Properties != null &&
                request.Context.Properties.TryGetValue("image_base64", out string imgB64) &&
                !string.IsNullOrWhiteSpace(imgB64))
            {
                messages.Add(new
                {
                    role = "user",
                    content = new object[]
                    {
                        new { type = "text", text = userContent },
                        new { type = "image_url", image_url = new { url = $"data:image/png;base64,{imgB64}" } }
                    }
                });
            }
            else
            {
                messages.Add(new { role = "user", content = userContent });
            }

            bool streaming = onTokenDelta != null;
            var payload = new Dictionary<string, object>
            {
                { "model", _options.Model.Trim() },
                { "messages", messages },
                { "temperature", _options.Temperature },
                { "top_p", _options.TopP },
                { "max_tokens", _options.MaxTokens > 0 ? _options.MaxTokens : 512 },
                { "stream", streaming }
            };
            if (_options.Seed >= 0) payload["seed"] = _options.Seed;
            if (_options.StopSequences != null && _options.StopSequences.Length > 0) payload["stop"] = _options.StopSequences;
            if (_options.StructuredJsonOutput)
            {
                payload["response_format"] = new { type = "json_object" };
            }

            var sw = Stopwatch.StartNew();
            using (var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                float timeoutSec = _options.TimeoutSeconds > 0 ? _options.TimeoutSeconds : 30f;
                cts.CancelAfter(TimeSpan.FromSeconds(timeoutSec));
                try
                {
                    using (var reqMsg = new HttpRequestMessage(HttpMethod.Post, url))
                    {
                        ApplyAuth(reqMsg);
                        reqMsg.Content = new StringContent(JsonConvert.SerializeObject(payload), Encoding.UTF8, "application/json");
                        using (HttpResponseMessage resp = await SharedClient.SendAsync(reqMsg, streaming ? HttpCompletionOption.ResponseHeadersRead : HttpCompletionOption.ResponseContentRead, cts.Token).ConfigureAwait(false))
                        {
                            if (!resp.IsSuccessStatusCode)
                            {
                                sw.Stop();
                                return BuildError(request, AiRequestStatus.Failed, $"HTTP_{(int)resp.StatusCode}", $"Server returned HTTP {(int)resp.StatusCode}.", sw.Elapsed.TotalMilliseconds);
                            }

                            if (streaming)
                            {
                                var sb = new StringBuilder();
                                var thinkFilter = new ThinkingTagStreamFilter();
                                using (Stream stream = await resp.Content.ReadAsStreamAsync().ConfigureAwait(false))
                                using (var reader = new StreamReader(stream, Encoding.UTF8))
                                {
                                    while (!reader.EndOfStream)
                                    {
                                        cts.Token.ThrowIfCancellationRequested();
                                        string line = await reader.ReadLineAsync().ConfigureAwait(false);
                                        if (string.IsNullOrWhiteSpace(line) || !line.StartsWith("data:", StringComparison.Ordinal)) continue;
                                        string data = line.Substring(5).Trim();
                                        if (data == "[DONE]") break;
                                        JObject chunk = JObject.Parse(data);
                                        string rawDelta = chunk["choices"]?[0]?["delta"]?["content"]?.ToString();
                                        if (!string.IsNullOrEmpty(rawDelta))
                                        {
                                            string cleanDelta = thinkFilter.Push(rawDelta);
                                            if (!string.IsNullOrEmpty(cleanDelta))
                                            {
                                                sb.Append(cleanDelta);
                                                onTokenDelta?.Invoke(cleanDelta);
                                            }
                                        }
                                    }
                                }
                                string tail = thinkFilter.Flush();
                                if (!string.IsNullOrEmpty(tail))
                                {
                                    sb.Append(tail);
                                    onTokenDelta?.Invoke(tail);
                                }
                                sw.Stop();
                                string fullAnswer = sb.ToString().Trim();
                                if (string.IsNullOrWhiteSpace(fullAnswer))
                                {
                                    return BuildError(request, AiRequestStatus.ValidationFailed, "EMPTY_RESPONSE", "OpenAI stream returned empty content.", sw.Elapsed.TotalMilliseconds);
                                }
                                return new AiQueryResponse
                                {
                                    ContractVersion = request.ContractVersion,
                                    RequestId = request.RequestId,
                                    SessionId = request.SessionId,
                                    ContextId = request.Context?.ContextId,
                                    Status = AiRequestStatus.Succeeded,
                                    Answer = fullAnswer,
                                    SpeechText = fullAnswer,
                                    ResponseOrigin = "openai_compatible",
                                    VerificationStatus = "llm_unverified",
                                    BackendVerified = false,
                                    LatencyMs = sw.Elapsed.TotalMilliseconds
                                };
                            }

                            string raw = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                            sw.Stop();

                            JObject obj;
                            try
                            {
                                obj = JObject.Parse(raw);
                            }
                            catch (JsonException ex)
                            {
                                return BuildError(request, AiRequestStatus.ValidationFailed, "INVALID_JSON", $"Invalid JSON: {ex.Message}", sw.Elapsed.TotalMilliseconds);
                            }

                            string rawAnswer = obj["choices"]?[0]?["message"]?["content"]?.ToString();
                            string answer = ThinkingTagStreamFilter.Strip(rawAnswer);
                            if (string.IsNullOrWhiteSpace(answer))
                            {
                                return BuildError(request, AiRequestStatus.ValidationFailed, "EMPTY_RESPONSE", "OpenAI-compatible response had empty content.", sw.Elapsed.TotalMilliseconds);
                            }

                            LastTotalTokens = obj["usage"]?["total_tokens"]?.Value<int>() ?? 0;

                            return new AiQueryResponse
                            {
                                ContractVersion = request.ContractVersion,
                                RequestId = request.RequestId,
                                SessionId = request.SessionId,
                                ContextId = request.Context?.ContextId,
                                Status = AiRequestStatus.Succeeded,
                                Answer = answer,
                                SpeechText = answer,
                                ResponseOrigin = "openai_compatible",
                                VerificationStatus = "llm_unverified",
                                BackendVerified = false,
                                LatencyMs = sw.Elapsed.TotalMilliseconds
                            };
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    sw.Stop();
                    return cancellationToken.IsCancellationRequested
                        ? BuildError(request, AiRequestStatus.Cancelled, "REQUEST_CANCELLED", "Request was cancelled.", sw.Elapsed.TotalMilliseconds)
                        : BuildError(request, AiRequestStatus.TimedOut, "REQUEST_TIMEOUT", $"Request timed out after {_options.TimeoutSeconds:0.##}s.", sw.Elapsed.TotalMilliseconds);
                }
                catch (Exception ex)
                {
                    sw.Stop();
                    return BuildError(request, AiRequestStatus.Failed, "TRANSPORT_ERROR", ex.Message, sw.Elapsed.TotalMilliseconds);
                }
            }
        }

        private void ApplyAuth(HttpRequestMessage reqMsg)
        {
            string token = _credentialProvider?.GetBearerToken();
            if (!string.IsNullOrWhiteSpace(token))
            {
                reqMsg.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }
        }

        private static bool TryBuildUrl(string rawEndpoint, string defaultSuffix, out string url, out string error)
        {
            url = string.Empty;
            if (string.IsNullOrWhiteSpace(rawEndpoint) ||
                !Uri.TryCreate(rawEndpoint.Trim(), UriKind.Absolute, out Uri uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                error = "EndpointUrl must be a valid http or https URL.";
                return false;
            }
            string trimmed = rawEndpoint.Trim().TrimEnd('/');
            url = trimmed.EndsWith(defaultSuffix, StringComparison.OrdinalIgnoreCase)
                ? trimmed
                : uri.GetLeftPart(UriPartial.Authority).TrimEnd('/') + defaultSuffix;
            error = string.Empty;
            return true;
        }

        private static AiQueryResponse BuildError(AiQueryRequest req, AiRequestStatus status, string code, string msg, double latencyMs) => new AiQueryResponse
        {
            ContractVersion = req.ContractVersion,
            RequestId = req.RequestId,
            SessionId = req.SessionId,
            ContextId = req.Context?.ContextId,
            Status = status,
            ResponseOrigin = "openai_compatible",
            VerificationStatus = "unverified",
            BackendVerified = false,
            LatencyMs = latencyMs,
            Error = new AiError { Code = code, Message = msg, IsRetryable = status == AiRequestStatus.TimedOut }
        };
    }
}
