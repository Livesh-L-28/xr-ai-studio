using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Events;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Voice;

namespace XRAI.Toolkit.Components
{
    public enum VoicePipelineState
    {
        Idle,
        Recording,
        Transcribing,
        Processing,
        Synthesizing,
        Playing,
        Error
    }

    /// <summary>
    /// Half-duplex voice lifecycle coordinator:
    /// Idle -> Recording -> Transcribing -> Processing -> Synthesizing -> Playing -> Idle.
    /// Preserves the text answer if TTS fails and prevents recording assistant playback.
    /// </summary>
    [AddComponentMenu("XR AI Toolkit/Voice Pipeline Controller")]
    public class VoicePipelineController : MonoBehaviour
    {
        [SerializeField] private AiMicrophoneRecorder microphone;
        [SerializeField] private AiAssistantComponent assistant;
        [SerializeField] private AiVoiceOutputComponent voiceOutput;
        [SerializeField] private string sttEndpointUrl = string.Empty;
        [SerializeField] private string language = "en";
        [SerializeField] private bool interruptPlaybackOnRecord = true;

        public UnityEvent<VoicePipelineState> OnStateChanged = new UnityEvent<VoicePipelineState>();
        public UnityEvent<string> OnTranscript = new UnityEvent<string>();
        public UnityEvent<string> OnTextAnswer = new UnityEvent<string>();
        public UnityEvent<string> OnError = new UnityEvent<string>();

        private CancellationTokenSource _cts;
        public VoicePipelineState State { get; private set; } = VoicePipelineState.Idle;
        public string LastTextAnswer { get; private set; } = string.Empty;
        public string LastError { get; private set; } = string.Empty;

        public void Bind(AiMicrophoneRecorder mic, AiAssistantComponent ai, AiVoiceOutputComponent tts, string sttUrl)
        {
            microphone = mic;
            assistant = ai;
            voiceOutput = tts;
            sttEndpointUrl = sttUrl ?? string.Empty;
        }

        public bool BeginRecording()
        {
            if (voiceOutput != null && voiceOutput.IsPlaying)
            {
                if (!interruptPlaybackOnRecord)
                {
                    Fail("HALF_DUPLEX_BUSY: Assistant is currently speaking.");
                    return false;
                }
                voiceOutput.Stop();
            }

            if (microphone == null)
            {
                Fail("NO_MICROPHONE_RECORDER: AiMicrophoneRecorder is not bound.");
                return false;
            }

            if (!microphone.StartRecording())
            {
                Fail("MICROPHONE_START_FAILED");
                return false;
            }

            SetState(VoicePipelineState.Recording);
            return true;
        }

        public Task<bool> EndRecordingAndProcessAsync(byte[] wavOverride = null)
        {
            byte[] wav = wavOverride ?? (microphone != null ? microphone.StopRecording() : Array.Empty<byte>());
            return ProcessWavTurnAsync(wav);
        }

        public async Task<bool> ProcessWavTurnAsync(byte[] wavBytes)
        {
            if (wavBytes == null || wavBytes.Length <= 44)
            {
                Fail("EMPTY_AUDIO: No valid PCM16 WAV audio captured.");
                return false;
            }

            Cancel();
            _cts = new CancellationTokenSource();
            CancellationToken ct = _cts.Token;

            SetState(VoicePipelineState.Transcribing);
            var stt = new RestSpeechToTextProvider(sttEndpointUrl);
            VoiceResult sttRes = await stt.TranscribeAsync(new VoiceRequest { AudioWavBytes = wavBytes, Language = language }, ct);
            if (!sttRes.Succeeded || string.IsNullOrWhiteSpace(sttRes.Transcript))
            {
                Fail(sttRes.Error?.Message ?? "STT transcription failed.");
                return false;
            }
            OnTranscript?.Invoke(sttRes.Transcript);

            SetState(VoicePipelineState.Processing);
            if (assistant == null)
            {
                Fail("NO_ASSISTANT: AiAssistantComponent is not bound.");
                return false;
            }

            AiQueryResponse aiRes = await assistant.AskAsync(sttRes.Transcript);
            if (ct.IsCancellationRequested)
            {
                SetState(VoicePipelineState.Idle);
                return false;
            }
            if (aiRes == null || aiRes.Status != AiRequestStatus.Succeeded)
            {
                Fail(aiRes?.Error?.Message ?? "LLM request failed.");
                return false;
            }

            // Preserve text answer even if TTS subsequently fails
            LastTextAnswer = aiRes.Answer;
            OnTextAnswer?.Invoke(LastTextAnswer);

            if (voiceOutput != null)
            {
                SetState(VoicePipelineState.Synthesizing);
                voiceOutput.Speak(LastTextAnswer);
                SetState(voiceOutput.IsPlaying ? VoicePipelineState.Playing : VoicePipelineState.Idle);
            }
            else
            {
                SetState(VoicePipelineState.Idle);
            }
            return true;
        }

        public void Cancel()
        {
            if (_cts != null && !_cts.IsCancellationRequested) _cts.Cancel();
            _cts?.Dispose();
            _cts = null;
            voiceOutput?.Stop();
            SetState(VoicePipelineState.Idle);
        }

        private void Fail(string msg)
        {
            LastError = msg;
            SetState(VoicePipelineState.Error);
            OnError?.Invoke(msg);
        }

        private void SetState(VoicePipelineState s)
        {
            State = s;
            OnStateChanged?.Invoke(s);
        }

        private void OnDestroy() => Cancel();
    }
}
