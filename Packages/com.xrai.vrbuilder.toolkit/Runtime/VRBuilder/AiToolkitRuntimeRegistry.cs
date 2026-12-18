using UnityEngine;
using UnityEngine.SceneManagement;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Evaluation;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Voice;

namespace XRAI.Toolkit.VRBuilder
{
    /// <summary>
    /// Runtime registry supplying the active AI provider, optional knowledge provider, and optional context provider
    /// without storing secrets or non-serializable instances inside VR Builder process JSON.
    /// </summary>
    public static class AiToolkitRuntimeRegistry
    {
        private static bool _sceneHookRegistered;

        public static IAiAssistantProvider Provider { get; set; }
        public static IKnowledgeProvider KnowledgeProvider { get; set; }
        public static IXrContextProvider ContextProvider { get; set; }
        public static ISopPreconditionEvaluator SopEvaluator { get; set; }
        public static EvaluationProfile ActiveEvaluationProfile { get; set; }
        public static ITextToSpeechProvider TtsProvider { get; set; }
        public static ISpeechToTextProvider SttProvider { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void OnDomainReload()
        {
            Provider = null;
            KnowledgeProvider = null;
            ContextProvider = null;
            SopEvaluator = null;
            ActiveEvaluationProfile = null;
            if (!_sceneHookRegistered)
            {
                SceneManager.sceneUnloaded += _ =>
                {
                    Provider = null;
                    KnowledgeProvider = null;
                    ContextProvider = null;
                    SopEvaluator = null;
                    ActiveEvaluationProfile = null;
                };
                _sceneHookRegistered = true;
            }
        }
    }
}
