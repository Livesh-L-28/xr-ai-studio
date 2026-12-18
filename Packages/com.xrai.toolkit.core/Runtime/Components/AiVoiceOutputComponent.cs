using System.Threading;
using UnityEngine;
using UnityEngine.Events;
using XRAI.Toolkit.Runtime;
using XRAI.Toolkit.Runtime.Voice;

namespace XRAI.Toolkit.Components
{
    [AddComponentMenu("XR AI Toolkit/AI Voice Output")]
    public class AiVoiceOutputComponent : MonoBehaviour
    {
        [SerializeField] private AudioSource audioSource;
        [SerializeField] private string ttsEndpointUrl = string.Empty;
        [SerializeField] private string voiceId = "default";
        [SerializeField] private string language = "en";
        [SerializeField] private float speechRate = 1.0f;
        [Range(0f, 1f)] [SerializeField] private float volume = 1.0f;
        [SerializeField] private bool mute = false;
        [Range(0f, 1f)] [SerializeField] private float spatialBlend = 0.0f;
        [Range(0.5f, 2f)] [SerializeField] private float playbackSpeed = 1.0f;
        [SerializeField] private bool interruptPrevious = true;

        public UnityEvent OnPlaybackStarted = new UnityEvent();
        public UnityEvent OnPlaybackStopped = new UnityEvent();
        public UnityEvent<string> OnPlaybackError = new UnityEvent<string>();

        private CancellationTokenSource _ttsCts;
        private AudioClip _runtimeClip;
        public bool IsPlaying => audioSource != null && audioSource.isPlaying;
        public string LastError { get; private set; } = string.Empty;
        public string PlaybackStatus { get; private set; } = "Idle";

        public void Bind(AudioSource source) => audioSource = source;
        public void ConfigureEndpoint(string url, string voice = "default", string lang = "en")
        {
            ttsEndpointUrl = url ?? string.Empty;
            voiceId = voice ?? "default";
            language = lang ?? "en";
        }

        public void ApplyAudioSettings(float vol, bool isMuted, float spatial, float speed, bool interrupt)
        {
            volume = Mathf.Clamp01(vol);
            mute = isMuted;
            spatialBlend = Mathf.Clamp01(spatial);
            playbackSpeed = Mathf.Clamp(speed, 0.5f, 2f);
            interruptPrevious = interrupt;
            if (audioSource != null)
            {
                audioSource.volume = volume;
                audioSource.mute = mute;
                audioSource.spatialBlend = spatialBlend;
                audioSource.pitch = playbackSpeed;
            }
        }

        public void Pause()
        {
            if (audioSource != null && audioSource.isPlaying)
            {
                audioSource.Pause();
                PlaybackStatus = "Paused";
            }
        }

        public void Resume()
        {
            if (audioSource != null && audioSource.clip != null && !audioSource.isPlaying)
            {
                audioSource.UnPause();
                PlaybackStatus = "Playing";
            }
        }

        public void Replay()
        {
            if (audioSource != null && audioSource.clip != null)
            {
                audioSource.Stop();
                ApplyAudioSettings(volume, mute, spatialBlend, playbackSpeed, interruptPrevious);
                audioSource.Play();
                PlaybackStatus = "Playing";
                OnPlaybackStarted?.Invoke();
            }
        }

        public void Stop()
        {
            if (_ttsCts != null && !_ttsCts.IsCancellationRequested) _ttsCts.Cancel();
            if (audioSource != null && audioSource.isPlaying) audioSource.Stop();
            PlaybackStatus = "Stopped";
            OnPlaybackStopped?.Invoke();
        }

        public void Interrupt(string newText)
        {
            Stop();
            Speak(newText);
        }

        public bool PlayWavBytes(byte[] wavBytes)
        {
            LastError = string.Empty;
            if (audioSource == null)
            {
                LastError = "MISSING_AUDIOSOURCE: No AudioSource bound to AiVoiceOutputComponent.";
                PlaybackStatus = "Error";
                OnPlaybackError?.Invoke(LastError);
                return false;
            }
            if (!WavUtility.TryCreateAudioClip(wavBytes, "XRAI_TTS", out AudioClip clip, out string wavErr))
            {
                LastError = wavErr;
                PlaybackStatus = "Error";
                OnPlaybackError?.Invoke(wavErr);
                return false;
            }

            if (interruptPrevious && audioSource.isPlaying) audioSource.Stop();
            ReleaseRuntimeClip();
            _runtimeClip = clip;
            ApplyAudioSettings(volume, mute, spatialBlend, playbackSpeed, interruptPrevious);
            audioSource.clip = clip;
            audioSource.Play();
            PlaybackStatus = "Playing";
            OnPlaybackStarted?.Invoke();
            return true;
        }

        public async void Speak(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            ITextToSpeechProvider tts = XraiToolkitServices.TtsProvider;
            if (tts == null && !string.IsNullOrWhiteSpace(ttsEndpointUrl))
            {
                tts = new RestTextToSpeechProvider(ttsEndpointUrl, new VoiceConfiguration { VoiceId = voiceId, Language = language, SpeechRate = speechRate });
            }
            if (tts == null)
            {
                LastError = "NO_TTS_PROVIDER: Configure ttsEndpointUrl or XraiToolkitServices.TtsProvider.";
                PlaybackStatus = "Error";
                OnPlaybackError?.Invoke(LastError);
                return;
            }

            _ttsCts?.Dispose();
            _ttsCts = new CancellationTokenSource();
            PlaybackStatus = "Synthesizing";
            VoiceResult res = await tts.SynthesizeAsync(new VoiceRequest { Text = text, VoiceId = voiceId, Language = language }, _ttsCts.Token);
            if (this == null) return;
            if (res == null || !res.Succeeded)
            {
                LastError = res?.Error?.Message ?? "TTS synthesis failed.";
                PlaybackStatus = "Error";
                OnPlaybackError?.Invoke(LastError);
                return;
            }
            PlayWavBytes(res.SynthesizedAudioWav);
        }

        private void ReleaseRuntimeClip()
        {
            if (_runtimeClip != null)
            {
                if (audioSource != null && audioSource.clip == _runtimeClip) audioSource.clip = null;
                Destroy(_runtimeClip);
                _runtimeClip = null;
            }
        }

        private void OnDestroy()
        {
            Stop();
            ReleaseRuntimeClip();
            _ttsCts?.Dispose();
        }
    }
}
