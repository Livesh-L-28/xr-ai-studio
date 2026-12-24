using System;

namespace XRAI.Toolkit.Runtime.Voice
{
    /// <summary>
    /// Coordinates barge-in / speech interruption between active TTS playback and incoming user speech (E07).
    /// Raises Interrupted whenever speech begins while playback is active.
    /// </summary>
    public sealed class SpeechInterruptionController
    {
        public bool IsSpeaking { get; private set; }
        public int InterruptionCount { get; private set; }
        public event Action Interrupted;

        public void NotifyPlaybackStarted() => IsSpeaking = true;
        public void NotifyPlaybackCompleted() => IsSpeaking = false;

        public bool NotifyUserSpeechDetected()
        {
            if (!IsSpeaking) return false;
            IsSpeaking = false;
            InterruptionCount++;
            Interrupted?.Invoke();
            return true;
        }
    }
}
