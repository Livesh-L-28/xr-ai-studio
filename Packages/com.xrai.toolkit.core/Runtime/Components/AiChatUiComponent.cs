using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using XRAI.Toolkit.Runtime;
using XRAI.Toolkit.Runtime.Actions;
using XRAI.Toolkit.Runtime.Context;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Evaluation;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Memory;
using XRAI.Toolkit.Runtime.Providers;
using XRAI.Toolkit.Runtime.Voice;

namespace XRAI.Toolkit.Components
{
    [AddComponentMenu("XR AI Toolkit/AI Chat UI")]
    public class AiChatUiComponent : MonoBehaviour
    {
        [SerializeField] private AiAssistantComponent assistant;
        [SerializeField] private InputField questionInput;
        [SerializeField] private Text responseText;
        [SerializeField] private Text errorText;
        [SerializeField] private GameObject loadingIndicator;

        public void Bind(AiAssistantComponent targetAssistant, InputField input, Text response, Text error = null)
        {
            assistant = targetAssistant;
            questionInput = input;
            responseText = response;
            errorText = error;
        }

        public void SubmitQuestion()
        {
            if (assistant == null || questionInput == null) return;
            if (errorText != null) errorText.text = string.Empty;
            if (loadingIndicator != null) loadingIndicator.SetActive(true);
            assistant.OnResponse.RemoveListener(HandleResponse);
            assistant.OnError.RemoveListener(HandleError);
            assistant.OnCancelled.RemoveListener(HandleCancelled);
            assistant.OnResponse.AddListener(HandleResponse);
            assistant.OnError.AddListener(HandleError);
            assistant.OnCancelled.AddListener(HandleCancelled);
            assistant.Ask(questionInput.text);
        }

        public void ClearConversation()
        {
            if (responseText != null) responseText.text = string.Empty;
            if (errorText != null) errorText.text = string.Empty;
            if (questionInput != null) questionInput.text = string.Empty;
            var mem = GetComponent<AiMemoryComponent>();
            mem?.ClearMemory();
        }

        public void CancelRequest()
        {
            assistant?.CancelActiveRequest();
            if (loadingIndicator != null) loadingIndicator.SetActive(false);
        }

        private void HandleResponse(string answer)
        {
            if (responseText != null) responseText.text = answer;
            if (loadingIndicator != null) loadingIndicator.SetActive(false);
            CleanupListeners();
        }

        private void HandleError(string err)
        {
            if (errorText != null) errorText.text = err;
            else if (responseText != null) responseText.text = $"Error: {err}";
            if (loadingIndicator != null) loadingIndicator.SetActive(false);
            CleanupListeners();
        }

        private void HandleCancelled()
        {
            if (loadingIndicator != null) loadingIndicator.SetActive(false);
            CleanupListeners();
        }

        private void CleanupListeners()
        {
            if (assistant == null) return;
            assistant.OnResponse.RemoveListener(HandleResponse);
            assistant.OnError.RemoveListener(HandleError);
            assistant.OnCancelled.RemoveListener(HandleCancelled);
        }
    }

    /// <summary>
    /// Intelligent NPC Framework component combining personality, memory, knowledge,
    /// approved actions, and optional Animator/Audio bindings without unrestricted scene control.
    /// </summary>
}
