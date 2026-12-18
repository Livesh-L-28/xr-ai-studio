using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEngine;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Providers;

namespace XRAI.Toolkit.Runtime.Voice
{
    /// <summary>
    /// REST-based Speech-to-Text provider (accepts base64 WAV JSON payload).
    /// </summary>
    public sealed class RestSpeechToTextProvider : ISpeechToTextProvider
    {
        private static readonly HttpClient SharedClient = new HttpClient();
        private readonly string _endpointUrl;
        private readonly ICredentialProvider _credentialProvider;

        public string ProviderName => "RestSpeechToTextProvider";

        public RestSpeechToTextProvider(string endpointUrl, ICredentialProvider credentialProvider = null)
        {
            _endpointUrl = endpointUrl ?? string.Empty;
            _credentialProvider = credentialProvider;
        }

        public async Task<VoiceResult> TranscribeAsync(VoiceRequest request, CancellationToken cancellationToken)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            if (string.IsNullOrWhiteSpace(_endpointUrl) ||
                !Uri.TryCreate(_endpointUrl, UriKind.Absolute, out Uri uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                return new VoiceResult { RequestId = request.RequestId, Succeeded = false, Error = new AiError { Code = "INVALID_STT_URL", Message = "STT endpoint URL must be http or https." } };
            }

            if (request.AudioWavBytes == null || request.AudioWavBytes.Length == 0)
            {
                return new VoiceResult { RequestId = request.RequestId, Succeeded = false, Error = new AiError { Code = "EMPTY_AUDIO", Message = "No audio WAV bytes provided." } };
            }

            try
            {
                var payload = new JObject
                {
                    ["request_id"] = request.RequestId,
                    ["session_id"] = request.SessionId,
                    ["language"] = request.Language,
                    ["audio_base64"] = Convert.ToBase64String(request.AudioWavBytes)
                };
                using (var reqMsg = new HttpRequestMessage(HttpMethod.Post, _endpointUrl))
                {
                    string tok = _credentialProvider?.GetBearerToken();
                    if (!string.IsNullOrWhiteSpace(tok)) reqMsg.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tok);
                    reqMsg.Content = new StringContent(payload.ToString(), Encoding.UTF8, "application/json");
                    using (HttpResponseMessage resp = await SharedClient.SendAsync(reqMsg, cancellationToken).ConfigureAwait(false))
                    {
                        string raw = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                        if (!resp.IsSuccessStatusCode)
                        {
                            return new VoiceResult { RequestId = request.RequestId, Succeeded = false, Error = new AiError { Code = $"HTTP_{(int)resp.StatusCode}", Message = $"STT returned HTTP {(int)resp.StatusCode}." } };
                        }
                        JObject obj = JObject.Parse(raw);
                        string transcript = obj["text"]?.ToString() ?? obj["transcript"]?.ToString() ?? string.Empty;
                        return new VoiceResult { RequestId = request.RequestId, Succeeded = !string.IsNullOrWhiteSpace(transcript), Transcript = transcript };
                    }
                }
            }
            catch (Exception ex)
            {
                return new VoiceResult { RequestId = request.RequestId, Succeeded = false, Error = new AiError { Code = "STT_ERROR", Message = ex.Message } };
            }
        }
    }

    /// <summary>
    /// Push-to-talk speech-to-LLM-to-speech pipeline controller.
    /// Reports NO_MICROPHONE_AVAILABLE cleanly when no capture device is present.
    /// </summary>
    public static class PushToTalkPipeline
    {
        public static bool HasMicrophoneAvailable() => Microphone.devices != null && Microphone.devices.Length > 0;

        public static async Task<(VoiceResult stt, AiQueryResponse llm, VoiceResult tts)> ExecuteFromWavAsync(
            byte[] wavBytes,
            string sessionId,
            ISpeechToTextProvider sttProvider,
            IAiAssistantProvider llmProvider,
            ITextToSpeechProvider ttsProvider,
            CancellationToken cancellationToken = default)
        {
            if (sttProvider == null)
            {
                return (new VoiceResult { Succeeded = false, Error = new AiError { Code = "NO_STT_PROVIDER", Message = "No ISpeechToTextProvider configured." } }, null, null);
            }

            VoiceResult stt = await sttProvider.TranscribeAsync(new VoiceRequest { SessionId = sessionId, AudioWavBytes = wavBytes }, cancellationToken).ConfigureAwait(false);
            if (!stt.Succeeded || string.IsNullOrWhiteSpace(stt.Transcript))
            {
                return (stt, null, null);
            }

            AiQueryResponse llm = llmProvider != null
                ? await llmProvider.QueryAsync(new AiQueryRequest { SessionId = sessionId, Question = stt.Transcript }, cancellationToken).ConfigureAwait(false)
                : null;
            if (llm == null || llm.Status != AiRequestStatus.Succeeded || ttsProvider == null)
            {
                return (stt, llm, null);
            }

            VoiceResult tts = await ttsProvider.SynthesizeAsync(new VoiceRequest { SessionId = sessionId, Text = llm.SpeechText ?? llm.Answer }, cancellationToken).ConfigureAwait(false);
            return (stt, llm, tts);
        }
    }
}
