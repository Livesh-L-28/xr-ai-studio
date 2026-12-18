using UnityEngine;
using UnityEngine.UI;

namespace XRAI.Toolkit.Components
{
    public enum VoiceOrbState
    {
        Idle,
        Listening,
        Processing,
        Speaking,
        Error
    }

    /// <summary>
    /// Genuine runtime Voice Orb state indicator driven by AiMicrophoneRecorder,
    /// AiAssistantComponent, and AiVoiceOutputComponent.
    /// </summary>
    [AddComponentMenu("XR AI Toolkit/UI/AI Voice Orb UI")]
    public class AiVoiceOrbUi : MonoBehaviour
    {
        [SerializeField] private XraiRuntimeTheme runtimeTheme;
        [SerializeField] private Image orbGraphic;
        [SerializeField] private Text stateLabel;
        [SerializeField] private AiMicrophoneRecorder microphone;
        [SerializeField] private AiAssistantComponent assistant;
        [SerializeField] private AiVoiceOutputComponent voiceOutput;

        [Header("State Colors")]
        [SerializeField] private Color idleColor = new Color(0.235f, 0.255f, 0.286f, 1f);
        [SerializeField] private Color listeningColor = new Color(0.396f, 0.663f, 0.604f, 1f);
        [SerializeField] private Color processingColor = new Color(0.639f, 0.710f, 0.796f, 1f);
        [SerializeField] private Color speakingColor = new Color(0.427f, 0.624f, 0.894f, 1f);
        [SerializeField] private Color errorColor = new Color(0.851f, 0.424f, 0.459f, 1f);

        public XraiRuntimeTheme RuntimeTheme => runtimeTheme;

        public void ApplyTheme(XraiRuntimeTheme theme)
        {
            runtimeTheme = theme;
            if (theme == null) return;
            idleColor = theme.voiceOrbIdleColor;
            listeningColor = theme.voiceOrbListeningColor;
            processingColor = theme.voiceOrbProcessingColor;
            speakingColor = theme.voiceOrbSpeakingColor;
            errorColor = theme.errorColor;
            if (stateLabel != null) stateLabel.color = theme.primaryText;
            EvaluateState();
        }

        private string _lastRuntimeError = string.Empty;
        public VoiceOrbState CurrentState { get; private set; } = VoiceOrbState.Idle;

        public void Bind(Image orb, Text label, AiMicrophoneRecorder mic = null, AiAssistantComponent ai = null, AiVoiceOutputComponent tts = null)
        {
            orbGraphic = orb;
            stateLabel = label;
            microphone = mic;
            assistant = ai;
            voiceOutput = tts;
            SubscribeEvents();
            EvaluateState();
        }

        private void OnEnable()
        {
            if (runtimeTheme != null) ApplyTheme(runtimeTheme);
            SubscribeEvents();
        }

        private void SubscribeEvents()
        {
            if (microphone != null)
            {
                microphone.OnRecordingStarted.RemoveListener(ClearError);
                microphone.OnRecordingError.RemoveListener(SetError);
                microphone.OnRecordingStarted.AddListener(ClearError);
                microphone.OnRecordingError.AddListener(SetError);
            }
            if (assistant != null)
            {
                assistant.OnError.RemoveListener(SetError);
                assistant.OnResponse.RemoveListener(ClearErrorOnStr);
                assistant.OnError.AddListener(SetError);
                assistant.OnResponse.AddListener(ClearErrorOnStr);
            }
            if (voiceOutput != null)
            {
                voiceOutput.OnPlaybackError.RemoveListener(SetError);
                voiceOutput.OnPlaybackError.AddListener(SetError);
            }
        }

        private void ClearError() => _lastRuntimeError = string.Empty;
        private void ClearErrorOnStr(string _) => _lastRuntimeError = string.Empty;
        public void SetError(string err)
        {
            _lastRuntimeError = err ?? "Voice/AI error";
            EvaluateState();
        }

        private void Update() => EvaluateState();

        public void EvaluateState()
        {
            VoiceOrbState next = VoiceOrbState.Idle;
            if (!string.IsNullOrEmpty(_lastRuntimeError))
                next = VoiceOrbState.Error;
            else if (microphone != null && microphone.IsRecording)
                next = VoiceOrbState.Listening;
            else if (assistant != null && assistant.IsBusy)
                next = VoiceOrbState.Processing;
            else if (voiceOutput != null && voiceOutput.IsPlaying)
                next = VoiceOrbState.Speaking;

            CurrentState = next;
            if (orbGraphic != null)
            {
                orbGraphic.color = next switch
                {
                    VoiceOrbState.Listening => listeningColor,
                    VoiceOrbState.Processing => processingColor,
                    VoiceOrbState.Speaking => speakingColor,
                    VoiceOrbState.Error => errorColor,
                    _ => idleColor
                };
            }
            if (stateLabel != null)
            {
                stateLabel.text = next == VoiceOrbState.Error ? $"Error: {_lastRuntimeError}" : next.ToString();
            }
        }
    }
}
