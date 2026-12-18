using System;
using System.Threading;
using System.Threading.Tasks;
using XRAI.Toolkit.Runtime.Contracts;

namespace XRAI.Toolkit.Runtime.Voice
{
    [Serializable]
    public sealed class VoiceConfiguration
    {
        public string Language { get; set; } = "en";
        public string VoiceId { get; set; } = "default";
        public float SpeechRate { get; set; } = 1.0f;
        public float TimeoutSeconds { get; set; } = 15f;
    }

    [Serializable]
    public sealed class VoiceRequest
    {
        public string RequestId { get; set; } = Guid.NewGuid().ToString("N");
        public string SessionId { get; set; } = string.Empty;
        public string Text { get; set; } = string.Empty;
        public byte[] AudioWavBytes { get; set; }
        public string Language { get; set; } = "en";
        public string VoiceId { get; set; } = "default";
    }

    [Serializable]
    public sealed class VoiceResult
    {
        public string RequestId { get; set; } = string.Empty;
        public bool Succeeded { get; set; }
        public string Transcript { get; set; } = string.Empty;
        public byte[] SynthesizedAudioWav { get; set; }
        public AiError Error { get; set; }
        public double LatencyMs { get; set; }
    }

    public interface ISpeechToTextProvider
    {
        string ProviderName { get; }
        Task<VoiceResult> TranscribeAsync(VoiceRequest request, CancellationToken cancellationToken);
    }

    public interface ITextToSpeechProvider
    {
        string ProviderName { get; }
        Task<VoiceResult> SynthesizeAsync(VoiceRequest request, CancellationToken cancellationToken);
    }
}
