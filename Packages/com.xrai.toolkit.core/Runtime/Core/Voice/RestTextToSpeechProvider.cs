using System;
using System.Diagnostics;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Providers;

namespace XRAI.Toolkit.Runtime.Voice
{
    /// <summary>
    /// Production REST Text-to-Speech provider supporting binary audio/wav or JSON base64 audio responses.
    /// </summary>
    public sealed class RestTextToSpeechProvider : ITextToSpeechProvider
    {
        private static readonly HttpClient SharedClient = new HttpClient();
        private readonly HttpClient _client;
        private readonly string _endpointUrl;
        private readonly ICredentialProvider _credentialProvider;
        private readonly VoiceConfiguration _config;

        public string ProviderName => "RestTextToSpeechProvider";

        public RestTextToSpeechProvider(
            string endpointUrl,
            VoiceConfiguration config = null,
            ICredentialProvider credentialProvider = null,
            HttpClient httpClient = null)
        {
            _client = httpClient ?? SharedClient;
            _endpointUrl = endpointUrl ?? string.Empty;
            _config = config ?? new VoiceConfiguration();
            _credentialProvider = credentialProvider;
        }

        public async Task<VoiceResult> SynthesizeAsync(VoiceRequest request, CancellationToken cancellationToken)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            if (string.IsNullOrWhiteSpace(_endpointUrl) ||
                !Uri.TryCreate(_endpointUrl, UriKind.Absolute, out Uri uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                return new VoiceResult
                {
                    RequestId = request.RequestId,
                    Succeeded = false,
                    Error = new AiError { Code = "INVALID_TTS_URL", Message = "TTS endpoint URL must be http or https." }
                };
            }
            if (string.IsNullOrWhiteSpace(request.Text))
            {
                return new VoiceResult
                {
                    RequestId = request.RequestId,
                    Succeeded = false,
                    Error = new AiError { Code = "EMPTY_TEXT", Message = "No text provided for TTS synthesis." }
                };
            }

            var sw = Stopwatch.StartNew();
            using (var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                float timeoutSec = _config.TimeoutSeconds > 0 ? _config.TimeoutSeconds : 15f;
                cts.CancelAfter(TimeSpan.FromSeconds(timeoutSec));
                try
                {
                    var payload = new JObject
                    {
                        ["request_id"] = request.RequestId,
                        ["session_id"] = request.SessionId,
                        ["text"] = request.Text,
                        ["voice"] = string.IsNullOrWhiteSpace(request.VoiceId) ? _config.VoiceId : request.VoiceId,
                        ["language"] = string.IsNullOrWhiteSpace(request.Language) ? _config.Language : request.Language,
                        ["speed"] = _config.SpeechRate
                    };

                    using (var reqMsg = new HttpRequestMessage(HttpMethod.Post, _endpointUrl))
                    {
                        string tok = _credentialProvider?.GetBearerToken();
                        if (!string.IsNullOrWhiteSpace(tok))
                        {
                            reqMsg.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tok);
                        }
                        reqMsg.Content = new StringContent(payload.ToString(), Encoding.UTF8, "application/json");

                        using (HttpResponseMessage resp = await _client.SendAsync(reqMsg, cts.Token).ConfigureAwait(false))
                        {
                            byte[] rawBytes = await resp.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                            sw.Stop();
                            if (!resp.IsSuccessStatusCode)
                            {
                                return new VoiceResult
                                {
                                    RequestId = request.RequestId,
                                    Succeeded = false,
                                    LatencyMs = sw.Elapsed.TotalMilliseconds,
                                    Error = new AiError { Code = $"HTTP_{(int)resp.StatusCode}", Message = $"TTS returned HTTP {(int)resp.StatusCode}." }
                                };
                            }

                            string mediaType = resp.Content.Headers.ContentType?.MediaType ?? string.Empty;
                            byte[] wavBytes = rawBytes;
                            if (mediaType.Contains("json", StringComparison.OrdinalIgnoreCase) ||
                                (rawBytes.Length > 0 && rawBytes[0] == (byte)'{'))
                            {
                                JObject obj = JObject.Parse(Encoding.UTF8.GetString(rawBytes));
                                string b64 = obj["audio_base64"]?.ToString() ?? obj["audio"]?.ToString() ?? string.Empty;
                                if (string.IsNullOrWhiteSpace(b64))
                                {
                                    return new VoiceResult
                                    {
                                        RequestId = request.RequestId,
                                        Succeeded = false,
                                        LatencyMs = sw.Elapsed.TotalMilliseconds,
                                        Error = new AiError { Code = "EMPTY_TTS_AUDIO", Message = "TTS JSON response did not include audio_base64." }
                                    };
                                }
                                wavBytes = Convert.FromBase64String(b64);
                            }

                            if (!WaveAudioValidator.IsSupportedPcm16(wavBytes))
                            {
                                return new VoiceResult
                                {
                                    RequestId = request.RequestId,
                                    Succeeded = false,
                                    LatencyMs = sw.Elapsed.TotalMilliseconds,
                                    Error = new AiError { Code = "INVALID_TTS_AUDIO", Message = "TTS returned invalid or empty audio data." }
                                };
                            }

                            return new VoiceResult
                            {
                                RequestId = request.RequestId,
                                Succeeded = true,
                                SynthesizedAudioWav = wavBytes,
                                LatencyMs = sw.Elapsed.TotalMilliseconds
                            };
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    sw.Stop();
                    return new VoiceResult
                    {
                        RequestId = request.RequestId,
                        Succeeded = false,
                        LatencyMs = sw.Elapsed.TotalMilliseconds,
                        Error = new AiError { Code = cancellationToken.IsCancellationRequested ? "TTS_CANCELLED" : "TTS_TIMEOUT", Message = "TTS synthesis cancelled or timed out." }
                    };
                }
                catch (Exception ex)
                {
                    sw.Stop();
                    return new VoiceResult
                    {
                        RequestId = request.RequestId,
                        Succeeded = false,
                        LatencyMs = sw.Elapsed.TotalMilliseconds,
                        Error = new AiError { Code = "TTS_ERROR", Message = ex.Message }
                    };
                }
            }
        }

        public static System.Collections.Generic.List<string> SplitSentences(string text, int maxCharsPerSegment = 240)
        {
            var list = new System.Collections.Generic.List<string>();
            if (string.IsNullOrWhiteSpace(text)) return list;
            string clean = Providers.ThinkingTagStreamFilter.Strip(text);
            string[] parts = System.Text.RegularExpressions.Regex.Split(clean, @"(?<=[\.!\?])\s+");
            var buf = new StringBuilder();
            foreach (string p in parts)
            {
                string s = p.Trim();
                if (string.IsNullOrEmpty(s)) continue;
                if (buf.Length > 0 && buf.Length + s.Length + 1 > maxCharsPerSegment)
                {
                    list.Add(buf.ToString().Trim());
                    buf.Clear();
                }
                if (buf.Length > 0) buf.Append(' ');
                buf.Append(s);
            }
            if (buf.Length > 0) list.Add(buf.ToString().Trim());
            return list;
        }
    }
}
