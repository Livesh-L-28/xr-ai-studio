using UnityEngine;

namespace XRAI.Toolkit.Runtime.Configuration
{
    [CreateAssetMenu(fileName = "EvaluationManagerProfile", menuName = "XR AI Toolkit/Profiles/Evaluation Manager Profile")]
    public sealed class XraiEvaluationManagerProfileAsset : XraiVersionedProfileAsset
    {
        public LlmProviderProfileAsset provider;
        public TextAsset datasetJson;
        public int maxCases = 100;
        [TextArea] public string systemPrompt = "Answer accurately and concisely.";
    }
}
