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
}
