using System;
using UnityEngine;

namespace XRAI.Toolkit.Runtime.Voice
{
    public enum VoiceSessionState
    {
        Idle,
        Listening,
        Transcribing,
        Synthesizing,
        Speaking
    }

    /// <summary>
    /// Unified voice session controller covering:
    /// - E03: Streaming partial transcript events
    /// - E08: Push-to-talk press/release state machine
    /// - E09: Multilingual language code configuration
    /// - E10: Spatial audio blend configuration for Unity AudioSource
    /// - E12: Voice lifecycle events for Unity behaviour and animation
    /// </summary>
    public sealed class VoiceSessionController
    {
        public VoiceSessionState State { get; private set; } = VoiceSessionState.Idle;
        public string LanguageCode { get; set; } = "en-US";
        public float SpatialBlend { get; set; } = 0.0f; // 0 = 2D, 1 = 3D
        public string LastPartialTranscript { get; private set; } = string.Empty;

        public event Action<VoiceSessionState> StateChanged;
        public event Action<string> StreamingTranscriptChunk;
        public event Action<string> ListeningStarted;
        public event Action ListeningStopped;

        public void BeginPushToTalk()
        {
            if (State == VoiceSessionState.Listening) return;
            SetState(VoiceSessionState.Listening);
            ListeningStarted?.Invoke(LanguageCode);
        }

        public void EndPushToTalk()
        {
            if (State != VoiceSessionState.Listening) return;
            ListeningStopped?.Invoke();
            SetState(VoiceSessionState.Transcribing);
        }

        public void PushStreamingChunk(string chunk)
        {
            if (string.IsNullOrEmpty(chunk)) return;
            LastPartialTranscript = string.IsNullOrEmpty(LastPartialTranscript)
                ? chunk
                : (LastPartialTranscript + " " + chunk).Trim();
            StreamingTranscriptChunk?.Invoke(chunk);
        }

        public void ApplySpatialSettings(AudioSource source)
        {
            if (source == null) return;
            source.spatialBlend = Mathf.Clamp01(SpatialBlend);
        }

        public void CompleteSpeaking()
        {
            SetState(VoiceSessionState.Idle);
        }

        public void SetState(VoiceSessionState next)
        {
            if (State == next) return;
            State = next;
            StateChanged?.Invoke(next);
        }
    }
}
