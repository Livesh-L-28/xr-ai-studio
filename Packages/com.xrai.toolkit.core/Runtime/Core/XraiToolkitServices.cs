using XRAI.Toolkit.Runtime.Actions;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Evaluation;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Voice;

namespace XRAI.Toolkit.Runtime
{
    /// <summary>
    /// Standalone, VR-Builder-independent runtime service registry.
    /// </summary>
    public static class XraiToolkitServices
    {
        public static IAiAssistantProvider Provider { get; set; }
        public static IXrContextProvider ContextProvider { get; set; }
        public static IKnowledgeProvider KnowledgeProvider { get; set; }
        public static OcrService OcrService { get; set; }
        public static ITextToSpeechProvider TtsProvider { get; set; }
        public static ISpeechToTextProvider SttProvider { get; set; }
        public static EvaluationProfile ActiveEvaluationProfile { get; set; }
        public static AiActionRegistry ActionRegistry { get; set; }
    }
}
