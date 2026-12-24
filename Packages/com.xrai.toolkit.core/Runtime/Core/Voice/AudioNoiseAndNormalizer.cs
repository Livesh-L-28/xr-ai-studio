using System;

namespace XRAI.Toolkit.Runtime.Voice
{
    /// <summary>
    /// Lightweight PCM noise gate and peak normalization utility (E06).
    /// Works identically on live microphone buffers and prerecorded audio fixtures.
    /// </summary>
    public static class AudioNoiseAndNormalizer
    {
        public static float[] ApplyNoiseGate(float[] samples, float threshold = 0.015f)
        {
            if (samples == null || samples.Length == 0) return Array.Empty<float>();
            var output = new float[samples.Length];
            for (int i = 0; i < samples.Length; i++)
                output[i] = Math.Abs(samples[i]) < threshold ? 0f : samples[i];
            return output;
        }

        public static float[] PeakNormalize(float[] samples, float targetPeak = 0.9f)
        {
            if (samples == null || samples.Length == 0) return Array.Empty<float>();
            float max = 0f;
            for (int i = 0; i < samples.Length; i++)
            {
                float a = Math.Abs(samples[i]);
                if (a > max) max = a;
            }
            if (max <= 1e-6f) return (float[])samples.Clone();
            float gain = Math.Clamp(targetPeak, 0.05f, 1.0f) / max;
            var output = new float[samples.Length];
            for (int i = 0; i < samples.Length; i++)
                output[i] = Math.Clamp(samples[i] * gain, -1f, 1f);
            return output;
        }
    }
}
