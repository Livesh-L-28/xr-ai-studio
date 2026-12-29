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
    /// Direct Ollama LLM adapter supporting /api/tags model discovery and /api/chat non-blocking inference.
    /// Never downloads models automatically and never substitutes mock responses on failure.
    /// </summary>
    public sealed class OllamaLlmProvider : IStreamingAiProvider, ILlmModelDiscoveryProvider, ICapabilityAwareProvider
    {
        private static readonly HttpClient SharedClient = new HttpClient();
        private readonly LlmGenerationOptions _options;

        public string ProviderName => "OllamaLlmProvider";
        public int LastPromptTokens { get; private set; }
        public int LastCompletionTokens { get; private set; }
        public ProviderCapabilities Capabilities { get; } = new ProviderCapabilities
        {
            SupportsStreaming = true,
            SupportsVision = true,
            SupportsToolCalling = true,
            SupportsModelDiscovery = true,
            IsLocalPrivacySafe = true
        };

        public OllamaLlmProvider(LlmGenerationOptions options)
        {
            _options = options ?? throw new ArgumentNullException(nameof(options));
        }

        public async Task<LlmModelDiscoveryResult> DiscoverModelsAsync(CancellationToken cancellationToken = default)
        {
            var res = new LlmModelDiscoveryResult();
            if (!TryNormalizeBaseUrl(_options.EndpointUrl, out string baseUrl, out string urlErr))
            {
                res.ErrorMessage = urlErr;
                return res;
            }

            var sw = Stopwatch.StartNew();
            using (var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                cts.CancelAfter(TimeSpan.FromSeconds(_options.TimeoutSeconds > 0 ? _options.TimeoutSeconds : 10f));
                try
                {
                    using (HttpResponseMessage resp = await SharedClient.GetAsync($"{baseUrl}/api/tags", cts.Token).ConfigureAwait(false))
                    {
                        string body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                        sw.Stop();
                        res.LatencyMs = sw.Elapsed.TotalMilliseconds;
                        if (!resp.IsSuccessStatusCode)
                        {
                            res.ErrorMessage = $"Ollama /api/tags returned HTTP {(int)resp.StatusCode}: {body}";
                            return res;
                        }

                        JObject obj = JObject.Parse(body);
                        JArray models = obj["models"] as JArray;
                        if (models != null)
                        {
                            foreach (JToken m in models)
                            {
                                string name = m?["name"]?.ToString();
                                if (!string.IsNullOrWhiteSpace(name)) res.Models.Add(name);
                            }
                        }
                        res.Success = true;
                        return res;
                    }
                }
                catch (OperationCanceledException)
                {
                    sw.Stop();
                    res.LatencyMs = sw.Elapsed.TotalMilliseconds;
                    res.ErrorMessage = cancellationToken.IsCancellationRequested ? "Cancelled." : "Timed out.";
                    return res;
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

            if (!TryNormalizeBaseUrl(_options.EndpointUrl, out string baseUrl, out string urlErr))
            {
                return BuildError(request, AiRequestStatus.Failed, "INVALID_URL", urlErr, 0);
            }
            if (string.IsNullOrWhiteSpace(_options.Model))
            {
                return BuildError(request, AiRequestStatus.Failed, "MISSING_MODEL", "Ollama model name is required.", 0);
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
            var userMsg = new Dictionary<string, object> { { "role", "user" }, { "content", userContent } };
            if (request.Context?.Properties != null &&
                request.Context.Properties.TryGetValue("image_base64", out string imgB64) &&
                !string.IsNullOrWhiteSpace(imgB64))
            {
                userMsg["images"] = new[] { imgB64 };
            }
            messages.Add(userMsg);

            bool streaming = onTokenDelta != null;
            var ollamaOptions = new Dictionary<string, object>
            {
                { "temperature", _options.Temperature },
                { "top_p", _options.TopP },
                { "top_k", _options.TopK > 0 ? _options.TopK : 40 },
                { "num_predict", _options.MaxTokens > 0 ? _options.MaxTokens : 512 },
                { "num_ctx", _options.ContextWindowTokens > 0 ? _options.ContextWindowTokens : 4096 }
            };
            if (_options.Seed >= 0) ollamaOptions["seed"] = _options.Seed;
            if (_options.StopSequences != null && _options.StopSequences.Length > 0) ollamaOptions["stop"] = _options.StopSequences;

            var payload = new Dictionary<string, object>
            {
                { "model", _options.Model.Trim() },
                { "stream", streaming },
                { "think", !_options.DisableReasoning },
                { "messages", messages },
                { "options", ollamaOptions }
            };
            if (_options.StructuredJsonOutput)
            {
                payload["format"] = "json";
            }

            var sw = Stopwatch.StartNew();
            double? modelLoadDurationMs = null;
            double? promptEvaluationDurationMs = null;
            double? generationDurationMs = null;
            using (var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                float timeoutSec = _options.TimeoutSeconds > 0 ? _options.TimeoutSeconds : 30f;
                cts.CancelAfter(TimeSpan.FromSeconds(timeoutSec));

                try
                {
                    string json = JsonConvert.SerializeObject(payload);
                    using (var reqMsg = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/api/chat"))
                    {
                        reqMsg.Content = new StringContent(json, Encoding.UTF8, "application/json");
                        using (HttpResponseMessage resp = await SharedClient.SendAsync(reqMsg, streaming ? HttpCompletionOption.ResponseHeadersRead : HttpCompletionOption.ResponseContentRead, cts.Token).ConfigureAwait(false))
                        {
                            if (!resp.IsSuccessStatusCode)
                            {
                                string errRaw = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                                sw.Stop();
                                return BuildError(request, AiRequestStatus.Failed, $"HTTP_{(int)resp.StatusCode}", $"Ollama returned HTTP {(int)resp.StatusCode}: {Truncate(errRaw, 256)}", sw.Elapsed.TotalMilliseconds);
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
                                        if (string.IsNullOrWhiteSpace(line)) continue;
                                        JObject chunk = JObject.Parse(line);
                                        string rawDelta = chunk["message"]?["content"]?.ToString();
                                        if (!string.IsNullOrEmpty(rawDelta))
                                        {
                                            string cleanDelta = thinkFilter.Push(rawDelta);
                                            if (!string.IsNullOrEmpty(cleanDelta))
                                            {
                                                sb.Append(cleanDelta);
                                                onTokenDelta?.Invoke(cleanDelta);
                                            }
                                        }
                                        if (chunk["done"]?.Value<bool>() == true)
                                        {
                                            LastPromptTokens = chunk["prompt_eval_count"]?.Value<int>() ?? 0;
                                            LastCompletionTokens = chunk["eval_count"]?.Value<int>() ?? 0;
                                            double? loadMs = ReadDurationMilliseconds(chunk, "load_duration");
                                            double? promptMs = ReadDurationMilliseconds(chunk, "prompt_eval_duration");
                                            double? generationMs = ReadDurationMilliseconds(chunk, "eval_duration");
                                            modelLoadDurationMs = loadMs;
                                            promptEvaluationDurationMs = promptMs;
                                            generationDurationMs = generationMs;
                                            break;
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
                                    return BuildError(request, AiRequestStatus.ValidationFailed, "EMPTY_RESPONSE", "Ollama stream returned empty content.", sw.Elapsed.TotalMilliseconds);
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
                                    ResponseOrigin = "ollama_local",
                                    VerificationStatus = "llm_unverified",
                                    BackendVerified = false,
                                    LatencyMs = sw.Elapsed.TotalMilliseconds,
                                    ModelLoadDurationMs = modelLoadDurationMs,
                                    PromptEvaluationDurationMs = promptEvaluationDurationMs,
                                    GenerationDurationMs = generationDurationMs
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
                            return BuildError(request, AiRequestStatus.ValidationFailed, "INVALID_JSON", $"Invalid Ollama JSON: {ex.Message}", sw.Elapsed.TotalMilliseconds);
                        }

                        string rawAnswer = obj["message"]?["content"]?.ToString();
                        string answer = ThinkingTagStreamFilter.Strip(rawAnswer);
                        if (string.IsNullOrWhiteSpace(answer))
                        {
                            return BuildError(request, AiRequestStatus.ValidationFailed, "EMPTY_RESPONSE", "Ollama returned empty message content.", sw.Elapsed.TotalMilliseconds);
                        }

                        LastPromptTokens = obj["prompt_eval_count"]?.Value<int>() ?? 0;
                        LastCompletionTokens = obj["eval_count"]?.Value<int>() ?? 0;
                        modelLoadDurationMs = ReadDurationMilliseconds(obj, "load_duration");
                        promptEvaluationDurationMs = ReadDurationMilliseconds(obj, "prompt_eval_duration");
                        generationDurationMs = ReadDurationMilliseconds(obj, "eval_duration");

                        return new AiQueryResponse
                        {
                            ContractVersion = request.ContractVersion,
                            RequestId = request.RequestId,
                            SessionId = request.SessionId,
                            ContextId = request.Context?.ContextId,
                            Status = AiRequestStatus.Succeeded,
                            Answer = answer,
                            SpeechText = answer,
                            ResponseOrigin = "ollama_local",
                            VerificationStatus = "llm_unverified",
                            BackendVerified = false,
                            LatencyMs = sw.Elapsed.TotalMilliseconds,
                            ModelLoadDurationMs = modelLoadDurationMs,
                            PromptEvaluationDurationMs = promptEvaluationDurationMs,
                            GenerationDurationMs = generationDurationMs
                        };
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    sw.Stop();
                    return cancellationToken.IsCancellationRequested
                        ? BuildError(request, AiRequestStatus.Cancelled, "REQUEST_CANCELLED", "Request was cancelled.", sw.Elapsed.TotalMilliseconds)
                        : BuildError(request, AiRequestStatus.TimedOut, "REQUEST_TIMEOUT", $"Ollama request timed out after {_options.TimeoutSeconds:0.##}s.", sw.Elapsed.TotalMilliseconds);
                }
                catch (Exception ex)
                {
                    sw.Stop();
                    return BuildError(request, AiRequestStatus.Failed, "TRANSPORT_ERROR", ex.Message, sw.Elapsed.TotalMilliseconds);
                }
            }
        }

        private static double? ReadDurationMilliseconds(JToken source, string propertyName)
        {
            JToken value = source?[propertyName];
            return value == null || value.Type == JTokenType.Null
                ? (double?)null
                : value.Value<double>() / 1_000_000d;
        }

        private static bool TryNormalizeBaseUrl(string raw, out string baseUrl, out string error)
        {
            baseUrl = string.Empty;
            if (string.IsNullOrWhiteSpace(raw) ||
                !Uri.TryCreate(raw.Trim(), UriKind.Absolute, out Uri uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                error = "Ollama EndpointUrl must be a valid http or https URL (e.g. http://127.0.0.1:11434).";
                return false;
            }
            baseUrl = uri.GetLeftPart(UriPartial.Authority).TrimEnd('/');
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
            ResponseOrigin = "ollama_local",
            VerificationStatus = "unverified",
            BackendVerified = false,
            LatencyMs = latencyMs,
            Error = new AiError { Code = code, Message = msg, IsRetryable = status == AiRequestStatus.TimedOut }
        };

        private static string Truncate(string s, int max) => string.IsNullOrEmpty(s) || s.Length <= max ? s : s.Substring(0, max);
    }
}
