using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace XRAI.Toolkit.Components
{
    /// <summary>
    /// Ready-to-use runtime Chat Panel UI supporting Send, Stop, Clear, Copy,
    /// scrollable history, and explicit error display.
    /// </summary>
    [AddComponentMenu("XR AI Toolkit/UI/AI Chat Panel UI")]
    public class AiChatPanelUi : MonoBehaviour
    {
        [SerializeField] private XraiRuntimeTheme runtimeTheme;
        [SerializeField] private AiAssistantComponent assistant;
        [SerializeField] private InputField inputField;
        [SerializeField] private Text historyText;
        [SerializeField] private Text statusText;
        [SerializeField] private Button sendButton;
        [SerializeField] private Button stopButton;
        [SerializeField] private Button clearButton;
        [SerializeField] private Button copyButton;

        public XraiRuntimeTheme RuntimeTheme => runtimeTheme;

        public void ApplyTheme(XraiRuntimeTheme theme)
        {
            runtimeTheme = theme;
            if (theme == null) return;
            var bg = GetComponent<Image>();
            if (bg != null) bg.color = theme.panelBackground;
            if (historyText != null) historyText.color = theme.primaryText;
            if (statusText != null) statusText.color = theme.secondaryText;
            if (sendButton != null)
            {
                var sbImg = sendButton.GetComponent<Image>();
                if (sbImg != null) sbImg.color = theme.surfaceColor;
            }
        }

        private readonly List<string> _lines = new List<string>();
        private string _lastAssistantReply = string.Empty;

        public void Bind(
            AiAssistantComponent targetAssistant,
            InputField input,
            Text history,
            Text status,
            Button send,
            Button stop,
            Button clear,
            Button copy)
        {
            assistant = targetAssistant;
            inputField = input;
            historyText = history;
            statusText = status;
            sendButton = send;
            stopButton = stop;
            clearButton = clear;
            copyButton = copy;
            WireButtons();
        }

        private void Awake()
        {
            if (runtimeTheme != null) ApplyTheme(runtimeTheme);
            WireButtons();
        }

        private void WireButtons()
        {
            if (sendButton != null)
            {
                sendButton.onClick.RemoveListener(Submit);
                sendButton.onClick.AddListener(Submit);
            }
            if (stopButton != null)
            {
                stopButton.onClick.RemoveListener(Stop);
                stopButton.onClick.AddListener(Stop);
            }
            if (clearButton != null)
            {
                clearButton.onClick.RemoveListener(Clear);
                clearButton.onClick.AddListener(Clear);
            }
            if (copyButton != null)
            {
                copyButton.onClick.RemoveListener(CopyLastResponse);
                copyButton.onClick.AddListener(CopyLastResponse);
            }
        }

        public void Submit()
        {
            if (assistant == null || inputField == null || string.IsNullOrWhiteSpace(inputField.text)) return;
            string q = inputField.text.Trim();
            inputField.text = string.Empty;
            _lines.Add($"You: {q}");
            RefreshText();
            if (statusText != null) statusText.text = "Processing...";

            assistant.OnResponse.RemoveListener(OnResp);
            assistant.OnError.RemoveListener(OnErr);
            assistant.OnCancelled.RemoveListener(OnCancel);
            assistant.OnResponse.AddListener(OnResp);
            assistant.OnError.AddListener(OnErr);
            assistant.OnCancelled.AddListener(OnCancel);
            assistant.Ask(q);
        }

        public void Stop()
        {
            assistant?.CancelActiveRequest();
            if (statusText != null) statusText.text = "Stopped";
        }

        public void Clear()
        {
            _lines.Clear();
            _lastAssistantReply = string.Empty;
            RefreshText();
            if (statusText != null) statusText.text = "Cleared";
            GetComponent<AiMemoryComponent>()?.ClearMemory();
        }

        public void CopyLastResponse()
        {
            if (!string.IsNullOrEmpty(_lastAssistantReply))
            {
                GUIUtility.systemCopyBuffer = _lastAssistantReply;
                if (statusText != null) statusText.text = "Copied response";
            }
        }

        private void OnResp(string answer)
        {
            _lastAssistantReply = answer ?? string.Empty;
            _lines.Add($"AI: {_lastAssistantReply}");
            RefreshText();
            if (statusText != null) statusText.text = "Ready";
        }

        private void OnErr(string err)
        {
            _lines.Add($"[Error] {err}");
            RefreshText();
            if (statusText != null) statusText.text = $"Error: {err}";
        }

        private void OnCancel()
        {
            if (statusText != null) statusText.text = "Cancelled";
        }

        private void RefreshText()
        {
            if (historyText != null) historyText.text = string.Join("\n\n", _lines);
        }
    }
}
