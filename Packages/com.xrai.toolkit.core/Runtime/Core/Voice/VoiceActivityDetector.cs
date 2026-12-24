using System;

namespace XRAI.Toolkit.Runtime.Voice
{
    /// <summary>
    /// Energy-based Voice Activity Detector (VAD) operating on normalized PCM float samples.
    /// Works identically on live microphone buffers and prerecorded audio fixtures.
    /// </summary>
    public sealed class VoiceActivityDetector
    {
        public float EnergyThresholdRms { get; set; } = 0.02f;

        public float ComputeRms(float[] samples)
        {
            if (samples == null || samples.Length == 0) return 0f;
            double sum = 0;
            for (int i = 0; i < samples.Length; i++)
                sum += samples[i] * samples[i];
            return (float)Math.Sqrt(sum / samples.Length);
        }

        public bool IsSpeechDetected(float[] samples)
        {
            return ComputeRms(samples) >= EnergyThresholdRms;
        }
    }
}
