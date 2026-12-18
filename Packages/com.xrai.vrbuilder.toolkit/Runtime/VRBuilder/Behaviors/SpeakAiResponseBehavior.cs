using System;
using System.Collections;
using System.Runtime.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.Scripting;
using VRBuilder.Core;
using VRBuilder.Core.Attributes;
using VRBuilder.Core.Behaviors;
using XRAI.Toolkit.Runtime;
using XRAI.Toolkit.Runtime.Session;
using XRAI.Toolkit.Runtime.Voice;

namespace XRAI.Toolkit.VRBuilder.Behaviors
{
    /// <summary>
    /// Optional speech synthesis behavior for the latest AI response.
    /// Gracefully records diagnostics and never crashes the procedure if TTS is unavailable or fails.
    /// </summary>
    [DataContract(IsReference = true)]
    public class SpeakAiResponseBehavior : Behavior<SpeakAiResponseBehavior.EntityData>
    {
        [DisplayName("Speak AI Response")]
        [DataContract(IsReference = true)]
        public class EntityData : IBehaviorData
        {
            [DataMember] [DisplayName("Session ID")] public string SessionId { get; set; } = "default";
            [DataMember] [DisplayName("Voice ID")] public string VoiceId { get; set; } = "default";
            [DataMember] [DisplayName("AudioSource Object Name")] public string AudioSourceObjectName { get; set; } = string.Empty;
            [DataMember] [DisplayName("Timeout (Seconds)")] public float TimeoutSeconds { get; set; } = 15f;
            public Metadata Metadata { get; set; }
            [IgnoreDataMember] public string Name => $"Speak AI Response ({SessionId})";
        }

        [JsonConstructor, Preserve]
        public SpeakAiResponseBehavior() : this("default") { }
        public SpeakAiResponseBehavior(string sessionId, string voiceId = "default", float timeoutSeconds = 15f, string audioSourceObjectName = "")
        {
            Data.SessionId = string.IsNullOrWhiteSpace(sessionId) ? "default" : sessionId;
            Data.VoiceId = string.IsNullOrWhiteSpace(voiceId) ? "default" : voiceId;
            Data.TimeoutSeconds = timeoutSeconds > 0f ? timeoutSeconds : 15f;
            Data.AudioSourceObjectName = audioSourceObjectName ?? string.Empty;
        }

        private class ActivatingProcess : StageProcess<EntityData>
        {
            private Task<VoiceResult> _task;
            private CancellationTokenSource _cts;
            public ActivatingProcess(EntityData data) : base(data) { }

            public override void Start()
            {
                _cts = new CancellationTokenSource(TimeSpan.FromSeconds(Data.TimeoutSeconds > 0f ? Data.TimeoutSeconds : 15f));
                ITextToSpeechProvider tts = AiToolkitRuntimeRegistry.TtsProvider;
                if (tts == null || !AiSessionManager.TryGetSession(Data.SessionId, out AiSessionContext sess) || sess.LastResponse == null)
                {
                    ToolkitDiagnosticRegistry.RecordEvent(nameof(SpeakAiResponseBehavior), "TTS skipped: provider or response unavailable.");
                    return;
                }

                string text = !string.IsNullOrWhiteSpace(sess.LastResponse.SpeechText)
                    ? sess.LastResponse.SpeechText
                    : sess.LastResponse.Answer;

                if (string.IsNullOrWhiteSpace(text)) return;

                _task = tts.SynthesizeAsync(new VoiceRequest
                {
                    SessionId = Data.SessionId,
                    Text = text,
                    VoiceId = Data.VoiceId
                }, _cts.Token);
            }

            public override IEnumerator Update()
            {
                while (_task != null && !_task.IsCompleted) yield return null;
                if (_task != null && _task.IsFaulted)
                {
                    ToolkitDiagnosticRegistry.RecordEvent(nameof(SpeakAiResponseBehavior), $"TTS failed safely: {_task.Exception?.GetBaseException().Message}");
                }
                else if (_task != null && _task.IsCompletedSuccessfully && _task.Result != null && _task.Result.Succeeded &&
                         WavUtility.TryCreateAudioClip(_task.Result.SynthesizedAudioWav, $"TTS_{Data.SessionId}", out AudioClip clip, out string wavErr))
                {
                    AudioSource source = null;
                    if (!string.IsNullOrWhiteSpace(Data.AudioSourceObjectName))
                    {
                        GameObject go = GameObject.Find(Data.AudioSourceObjectName);
                        if (go != null) source = go.GetComponent<AudioSource>();
                    }
                    if (source == null) source = UnityEngine.Object.FindFirstObjectByType<AudioSource>();

                    if (source != null)
                    {
                        source.PlayOneShot(clip);
                        ToolkitDiagnosticRegistry.RecordEvent(nameof(SpeakAiResponseBehavior), $"Played TTS AudioClip ({clip.length:F2}s) on '{source.gameObject.name}'.");
                    }
                    else
                    {
                        ToolkitDiagnosticRegistry.RecordEvent(nameof(SpeakAiResponseBehavior), $"Synthesized AudioClip ({clip.length:F2}s); no AudioSource in scene.");
                    }
                }
                else if (_task != null && _task.IsCompletedSuccessfully && _task.Result != null && !_task.Result.Succeeded)
                {
                    ToolkitDiagnosticRegistry.RecordEvent(nameof(SpeakAiResponseBehavior), $"TTS provider error: {_task.Result.Error?.Message}");
                }
            }

            public override void End() { _cts?.Cancel(); _cts?.Dispose(); _cts = null; }
            public override void FastForward() { _cts?.Cancel(); }
        }

        public override IStageProcess GetActivatingProcess() => new ActivatingProcess(Data);
    }
}
