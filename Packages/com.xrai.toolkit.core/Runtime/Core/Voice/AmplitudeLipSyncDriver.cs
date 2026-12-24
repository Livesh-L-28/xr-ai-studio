using System;

namespace XRAI.Toolkit.Runtime.Voice
{
    /// <summary>
    /// Normalized RMS-to-blendshape lip-sync driver interface and amplitude envelope estimator (E11).
    /// Compatible with Unity SkinnedMeshRenderer avatars without bundling any avatar assets.
    /// </summary>
    public interface IAvatarLipSyncSink
    {
        void SetMouthOpenWeight(float normalizedWeight01);
    }

    public sealed class AmplitudeLipSyncDriver
    {
        private readonly VoiceActivityDetector _vad = new VoiceActivityDetector();
        public float Gain { get; set; } = 4.0f;

        public float UpdateFromSamples(float[] samples, IAvatarLipSyncSink sink)
        {
            float rms = _vad.ComputeRms(samples);
            float weight = Math.Clamp(rms * Gain, 0f, 1f);
            sink?.SetMouthOpenWeight(weight);
            return weight;
        }
    }
}
