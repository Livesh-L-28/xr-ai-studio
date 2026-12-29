using UnityEngine;
using XRAI.Toolkit.Runtime.Workflow;

namespace XRAI.Toolkit.Runtime.Configuration
{
    [CreateAssetMenu(fileName = "EvaluationManagerProfile", menuName = "XR AI Toolkit/Profiles/Evaluation Manager Profile")]
    public sealed class XraiEvaluationManagerProfileAsset : XraiVersionedProfileAsset
    {
        public LlmProviderProfileAsset provider;
        public TextAsset datasetJson;
        public int maxCases = 100;
        [TextArea] public string systemPrompt = "Answer accurately and concisely.";
        public WorkflowAsset ragWorkflow;
        public TextAsset ragSemanticDatasetJson;
        public EmbeddingProviderProfileAsset semanticEmbeddingProvider;
        [Range(0f, 1f)] public float minimumSemanticSimilarity = 0.78f;
    }
}
