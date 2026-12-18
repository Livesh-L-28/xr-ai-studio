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
    [Serializable]
    public sealed class WatchedPropertyBinding
    {
        public string label = string.Empty;
        public Component targetComponent;
        public string memberName = string.Empty;
    }

    [AddComponentMenu("XR AI Toolkit/AI Scene Observer")]
    public class AiSceneObserverComponent : MonoBehaviour
    {
        [SerializeField] private string objectId = string.Empty;
        [SerializeField] private string objectType = "equipment";
        [SerializeField] private string initialKey = "state";
        [SerializeField] private string initialValue = "idle";
        [Header("Approved Safe Properties")]
        [SerializeField] private bool exposeActiveState = true;
        [SerializeField] private bool exposePosition = false;
        [SerializeField] private bool exposeRotation = false;
        [SerializeField] private bool exposeAnimatorState = false;
        [SerializeField] private List<WatchedPropertyBinding> propertyBindings = new List<WatchedPropertyBinding>();

        public string ObjectId => string.IsNullOrWhiteSpace(objectId) ? gameObject.name : objectId;
        public List<WatchedPropertyBinding> PropertyBindings => propertyBindings;

        private void OnEnable()
        {
            ContextManager.RegisterObject(new SemanticObjectDescriptor
            {
                ObjectId = ObjectId,
                ScopeKey = ContextManager.GetSceneScopeKey(gameObject.scene),
                ObjectType = objectType,
                DisplayName = gameObject.name,
                ObservedState = BuildApprovedState()
            }, allowOverwrite: true);
        }

        private void OnDisable() => ContextManager.UnregisterObject(ObjectId, ContextManager.GetSceneScopeKey(gameObject.scene));

        public void SyncApprovedProperties()
        {
            if (this == null || gameObject == null) return;
            ContextManager.UpdateObservedState(ObjectId, BuildApprovedState(), ContextManager.GetSceneScopeKey(gameObject.scene));
        }

        public void AddPropertyBinding(Component comp, string memberName, string label = "")
        {
            if (comp == null || string.IsNullOrWhiteSpace(memberName)) return;
            propertyBindings.Add(new WatchedPropertyBinding
            {
                label = string.IsNullOrWhiteSpace(label) ? $"{comp.gameObject.name}.{memberName}" : label,
                targetComponent = comp,
                memberName = memberName
            });
            SyncApprovedProperties();
        }

        public void SetObservedValue(string key, string value)
            => ContextManager.UpdateObservedState(ObjectId, new Dictionary<string, string> { { key, value } }, ContextManager.GetSceneScopeKey(gameObject.scene));

        public Dictionary<string, string> BuildApprovedState()
        {
            var dict = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                { initialKey, initialValue }
            };
            if (exposeActiveState) dict["active"] = gameObject.activeSelf ? "true" : "false";
            if (exposePosition) dict["position"] = transform.position.ToString("F2");
            if (exposeRotation) dict["rotation"] = transform.eulerAngles.ToString("F1");
            if (exposeAnimatorState)
            {
                Animator anim = GetComponent<Animator>();
                if (anim != null && anim.runtimeAnimatorController != null)
                {
                    dict["animator_enabled"] = anim.enabled ? "true" : "false";
                }
            }

            if (propertyBindings != null)
            {
                foreach (WatchedPropertyBinding b in propertyBindings)
                {
                    if (b == null || b.targetComponent == null || string.IsNullOrWhiteSpace(b.memberName)) continue;
                    if (TryReadSafeMember(b.targetComponent, b.memberName, out string val))
                    {
                        string key = string.IsNullOrWhiteSpace(b.label) ? $"{b.targetComponent.gameObject.name}.{b.memberName}" : b.label;
                        dict[key] = val;
                    }
                }
            }
            return dict;
        }

        public static bool IsSafeValueType(Type t)
        {
            if (t == null) return false;
            return t == typeof(bool) || t == typeof(int) || t == typeof(float) || t == typeof(double) ||
                   t == typeof(string) || t.IsEnum || t == typeof(Vector2) || t == typeof(Vector3);
        }

        private static bool TryReadSafeMember(Component comp, string memberName, out string formatted)
        {
            formatted = string.Empty;
            if (comp == null || string.IsNullOrWhiteSpace(memberName)) return false;
            Type type = comp.GetType();
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance;
            System.Reflection.PropertyInfo prop = type.GetProperty(memberName, flags);
            if (prop != null && prop.CanRead && prop.GetIndexParameters().Length == 0 && IsSafeValueType(prop.PropertyType))
            {
                object v = prop.GetValue(comp);
                formatted = v?.ToString() ?? string.Empty;
                return true;
            }
            System.Reflection.FieldInfo field = type.GetField(memberName, flags);
            if (field != null && IsSafeValueType(field.FieldType))
            {
                object v = field.GetValue(comp);
                formatted = v?.ToString() ?? string.Empty;
                return true;
            }
            return false;
        }
    }

    [AddComponentMenu("XR AI Toolkit/AI Knowledge Assistant")]
    public class AiKnowledgeAssistantComponent : MonoBehaviour
    {
        [SerializeField] private string knowledgeBaseId = "kb-local";
        [SerializeField] private int topK = 4;
        [SerializeField] private AiAssistantComponent assistant;

        public KnowledgeRetrievalResult LastRetrieval { get; private set; }

        public void Bind(AiAssistantComponent targetAssistant, string kbId = null)
        {
            assistant = targetAssistant;
            if (!string.IsNullOrWhiteSpace(kbId)) knowledgeBaseId = kbId.Trim();
        }

        public void ConfigureKnowledgeBase(string kbId)
        {
            if (!string.IsNullOrWhiteSpace(kbId)) knowledgeBaseId = kbId.Trim();
        }

        public void IngestTextFile(string path)
        {
            DocumentIngestionResult res = DocumentIngestionService.IngestFile(path, knowledgeBaseId);
            if (res.Success)
            {
                XraiToolkitServices.KnowledgeProvider = new InMemoryKnowledgeProvider(res.Chunks);
            }
        }

        public async Task<KnowledgeRetrievalResult> RetrieveAsync(string query)
        {
            IKnowledgeProvider kp = XraiToolkitServices.KnowledgeProvider;
            if (kp == null) return new KnowledgeRetrievalResult { Supported = false, Status = KnowledgeRetrievalStatus.Unsupported };
            LastRetrieval = await kp.RetrieveAsync(new KnowledgeQuery { KnowledgeBaseId = knowledgeBaseId, QueryText = query, TopK = topK }, CancellationToken.None);
            return LastRetrieval;
        }

        public async Task<AiQueryResponse> AskGroundedAsync(string question)
        {
            KnowledgeRetrievalResult ret = await RetrieveAsync(question);
            if (assistant == null) return null;
            return await assistant.AskAsync(question, ret?.Evidence);
        }
    }

    [AddComponentMenu("XR AI Toolkit/AI Object Assistant")]
    public class AiObjectAssistantComponent : MonoBehaviour
    {
        [SerializeField] private AiSceneObserverComponent targetObserver;
        [SerializeField] private AiAssistantComponent assistant;

        public void Bind(AiSceneObserverComponent observer, AiAssistantComponent targetAssistant)
        {
            targetObserver = observer;
            assistant = targetAssistant;
        }

        public void AskAboutObject(string question)
        {
            string target = targetObserver != null ? targetObserver.ObjectId : gameObject.name;
            targetObserver?.SyncApprovedProperties();
            var cm = new ContextManager { SelectedTargetId = target };
            XraiToolkitServices.ContextProvider = cm;
            assistant?.Ask(question);
        }
    }

    [AddComponentMenu("XR AI Toolkit/AI Event Trigger")]
    public class AiEventTriggerComponent : MonoBehaviour
    {
        [SerializeField] private AiAssistantComponent assistant;
        [SerializeField] private string promptTemplate = "User interacted with this object. Provide brief guidance.";
        public void Trigger() => assistant?.Ask(promptTemplate);
    }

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
    [AddComponentMenu("XR AI Toolkit/AI NPC Controller")]
    public class AiNpcControllerComponent : MonoBehaviour
    {
        [SerializeField] private string npcName = "Guide NPC";
        [TextArea(2, 4)] [SerializeField] private string personalityPrompt = "You are a helpful virtual museum guide.";
        [SerializeField] private string animatorTrigger = "Talk";
        [SerializeField] private AiAssistantComponent assistant;
        [SerializeField] private AiMemoryComponent memory;
        [SerializeField] private AiActionControllerComponent actionController;
        [SerializeField] private AiVoiceOutputComponent voiceOutput;
        [SerializeField] private Animator animator;

        public string NpcName => npcName;

        public void Bind(AiAssistantComponent targetAssistant, AiMemoryComponent targetMemory = null, AiActionControllerComponent targetActions = null, Animator targetAnimator = null)
        {
            assistant = targetAssistant;
            memory = targetMemory;
            actionController = targetActions;
            animator = targetAnimator;
        }

        public void TalkToNpc(string playerMessage)
        {
            if (assistant == null) return;
            assistant.SetSystemPrompt($"Role: {npcName}. {personalityPrompt}");
            memory?.RecordUserTurn(playerMessage);
            if (animator != null && !string.IsNullOrWhiteSpace(animatorTrigger) && animator.runtimeAnimatorController != null)
            {
                foreach (AnimatorControllerParameter p in animator.parameters)
                {
                    if (p.type == AnimatorControllerParameterType.Trigger && p.name == animatorTrigger)
                    {
                        animator.SetTrigger(animatorTrigger);
                        break;
                    }
                }
            }
            assistant.Ask(playerMessage);
        }
    }
}
