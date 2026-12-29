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
    [AddComponentMenu("XR AI Toolkit/AI Knowledge Assistant")]
    public class AiKnowledgeAssistantComponent : MonoBehaviour
    {
        [SerializeField] private string knowledgeBaseId = "kb-local";
        [SerializeField] private int topK = 4;
        [SerializeField] private RetrievalPipelineOptions retrievalOptions = new RetrievalPipelineOptions();
        [SerializeField] private AiAssistantComponent assistant;

        [SerializeField] private TextAsset sourceDocument;
        private IKnowledgeProvider _localKnowledgeProvider;

        private void Awake()
        {
            if (sourceDocument != null) LoadDocument();
        }

        public void BindDocument(TextAsset document)
        {
            sourceDocument = document;
            _localKnowledgeProvider = null;
            if (sourceDocument != null) LoadDocument();
        }

        private void LoadDocument()
        {
            var result = DocumentIngestionService.IngestTextAsset(sourceDocument, knowledgeBaseId);
            if (!result.Success) throw new InvalidOperationException("The assigned knowledge document could not be ingested.");
            _localKnowledgeProvider = new InMemoryKnowledgeProvider(result.Chunks);
        }

        public KnowledgeRetrievalResult LastRetrieval { get; private set; }

        public void Bind(AiAssistantComponent targetAssistant, string kbId = null)
        {
            assistant = targetAssistant;
            if (!string.IsNullOrWhiteSpace(kbId)) knowledgeBaseId = kbId.Trim();
            if (sourceDocument != null) LoadDocument();
        }

        public void ConfigureKnowledgeBase(string kbId)
        {
            if (!string.IsNullOrWhiteSpace(kbId)) knowledgeBaseId = kbId.Trim();
            if (sourceDocument != null) LoadDocument();
        }

        public void IngestTextFile(string path)
        {
            DocumentIngestionResult res = DocumentIngestionService.IngestFile(path, knowledgeBaseId);
            if (res.Success)
            {
                _localKnowledgeProvider = new InMemoryKnowledgeProvider(res.Chunks);
            }
        }

        public async Task<KnowledgeRetrievalResult> RetrieveAsync(string query, CancellationToken cancellationToken = default)
        {
            if (_localKnowledgeProvider == null && sourceDocument != null) LoadDocument();
            IKnowledgeProvider kp = _localKnowledgeProvider ?? XraiToolkitServices.KnowledgeProvider;
            if (kp == null) return new KnowledgeRetrievalResult { Supported = false, Status = KnowledgeRetrievalStatus.Unsupported };
            LastRetrieval = await new ConfiguredKnowledgeProvider(kp, retrievalOptions).RetrieveAsync(new KnowledgeQuery { KnowledgeBaseId = knowledgeBaseId, QueryText = query, TopK = topK }, cancellationToken);
            return LastRetrieval;
        }

        public async Task<AiQueryResponse> AskGroundedAsync(string question)
        {
            KnowledgeRetrievalResult ret = await RetrieveAsync(question);
            if (assistant == null) return null;
            return await assistant.AskAsync(question, ret?.Evidence);
        }
    }
}
