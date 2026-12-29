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
