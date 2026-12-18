using System;
using UnityEngine;
using UnityEngine.Events;
using XRAI.Toolkit.Runtime.Voice;

namespace XRAI.Toolkit.Components
{
    /// <summary>
    /// Genuine Unity Microphone capture component with device discovery, permission check,
    /// RMS audio-level measurement, max-duration limits, and PCM16 WAV encoding.
    /// </summary>
    [AddComponentMenu("XR AI Toolkit/AI Microphone Recorder")]
    public class AiMicrophoneRecorder : MonoBehaviour
    {
        [SerializeField] private string selectedDevice = string.Empty;
        [SerializeField] private int sampleRate = 16000;
        [SerializeField] private int maxDurationSeconds = 15;
        [SerializeField] private float silenceRmsThreshold = 0.005f;

        public UnityEvent OnRecordingStarted = new UnityEvent();
        public UnityEvent<byte[]> OnRecordingCompleted = new UnityEvent<byte[]>();
        public UnityEvent<string> OnRecordingError = new UnityEvent<string>();

        private AudioClip _recordingClip;
        private float _startTime;

        public bool IsRecording => !string.IsNullOrEmpty(ActiveDevice) && Microphone.IsRecording(ActiveDevice);
        public string ActiveDevice => !string.IsNullOrWhiteSpace(selectedDevice)
            ? selectedDevice
            : (Microphone.devices != null && Microphone.devices.Length > 0 ? Microphone.devices[0] : string.Empty);

        public static string[] GetAvailableDevices() => Microphone.devices ?? Array.Empty<string>();

        public void SelectDevice(string deviceName) => selectedDevice = deviceName ?? string.Empty;

        public void ToggleRecording()
        {
            if (IsRecording) StopRecording();
            else StartRecording();
        }

        public bool StartRecording()
        {
            if (IsRecording) return true;

            if (Microphone.devices == null || Microphone.devices.Length == 0)
            {
                OnRecordingError?.Invoke("NO_MICROPHONE_AVAILABLE: No microphone capture device detected.");
                return false;
            }
            if (!Application.HasUserAuthorization(UserAuthorization.Microphone))
            {
                Application.RequestUserAuthorization(UserAuthorization.Microphone);
                if (!Application.HasUserAuthorization(UserAuthorization.Microphone))
                {
                    OnRecordingError?.Invoke("MICROPHONE_PERMISSION_DENIED: Microphone permission is not granted.");
                    return false;
                }
            }

            string dev = ActiveDevice;
            _recordingClip = Microphone.Start(dev, false, Mathf.Clamp(maxDurationSeconds, 1, 60), Mathf.Clamp(sampleRate, 8000, 48000));
            if (_recordingClip == null)
            {
                OnRecordingError?.Invoke($"MICROPHONE_START_FAILED: Could not start recording on '{dev}'.");
                return false;
            }
            _startTime = Time.realtimeSinceStartup;
            OnRecordingStarted?.Invoke();
            return true;
        }

        public byte[] StopRecording()
        {
            if (!IsRecording || _recordingClip == null) return Array.Empty<byte>();

            string dev = ActiveDevice;
            int pos = Microphone.GetPosition(dev);
            Microphone.End(dev);

            int sampleCount = pos > 0 ? pos : Mathf.Min(_recordingClip.samples, Mathf.RoundToInt((Time.realtimeSinceStartup - _startTime) * _recordingClip.frequency));
            if (sampleCount <= 0)
            {
                OnRecordingError?.Invoke("EMPTY_RECORDING: Captured zero audio samples.");
                return Array.Empty<byte>();
            }

            float rms = MeasureRms(_recordingClip, sampleCount);
            if (rms < silenceRmsThreshold)
            {
                OnRecordingError?.Invoke("SILENCE_DETECTED: Recorded audio is below silence threshold.");
                return Array.Empty<byte>();
            }

            byte[] wav = WavUtility.EncodePcm16Wav(_recordingClip, sampleCount);
            OnRecordingCompleted?.Invoke(wav);
            return wav;
        }

        public float GetCurrentInputLevel()
        {
            if (!IsRecording || _recordingClip == null) return 0f;
            int pos = Microphone.GetPosition(ActiveDevice);
            if (pos <= 0) return 0f;
            int window = Mathf.Min(256, pos);
            var buf = new float[window * _recordingClip.channels];
            _recordingClip.GetData(buf, Mathf.Max(0, pos - window));
            double sum = 0;
            for (int i = 0; i < buf.Length; i++) sum += buf[i] * buf[i];
            return Mathf.Sqrt((float)(sum / Mathf.Max(1, buf.Length)));
        }

        private void Update()
        {
            if (IsRecording && Time.realtimeSinceStartup - _startTime >= maxDurationSeconds)
            {
                StopRecording();
            }
        }

        private static float MeasureRms(AudioClip clip, int sampleFrames)
        {
            int count = Mathf.Min(clip.samples * clip.channels, sampleFrames * clip.channels);
            if (count <= 0) return 0f;
            var samples = new float[count];
            clip.GetData(samples, 0);
            double sum = 0;
            for (int i = 0; i < samples.Length; i++) sum += samples[i] * samples[i];
            return Mathf.Sqrt((float)(sum / samples.Length));
        }
    }
}
