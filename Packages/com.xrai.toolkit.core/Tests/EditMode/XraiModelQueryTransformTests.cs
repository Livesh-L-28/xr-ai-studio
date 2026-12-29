using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Workflow;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiModelQueryTransformTests
    {
        private sealed class PlannerProtocol : IAiAssistantProvider
        {
            public string ProviderName => "Protocol";
            public string Text;
            public Task<AiQueryResponse> QueryAsync(AiQueryRequest request, CancellationToken ct)
                => Task.FromResult(new AiQueryResponse { Status = AiRequestStatus.Succeeded, Answer = Text });
        }
        private sealed class RecordingKnowledge : IKnowledgeProvider
        {
            public string ProviderName => "Recording";
            public bool SupportsDirectRetrieval => true;
            public List<KnowledgeQuery> Queries = new List<KnowledgeQuery>();
            public Task<KnowledgeRetrievalResult> RetrieveAsync(KnowledgeQuery query, CancellationToken ct)
            {
                Queries.Add(query);
                return Task.FromResult(new KnowledgeRetrievalResult { Status = KnowledgeRetrievalStatus.Empty });
            }
        }
        [Test]
        public async Task OriginalQuestionAndFiltersSurviveTransformationPipeline()
        {
            var source = new RecordingKnowledge();
            var transformer = new LlmQueryTransformProvider(new PlannerProtocol { Text = "{\"queries\":[\"copper insulation\",\"wire safety\"]}" });
            var pipeline = new ConfiguredKnowledgeProvider(source, new RetrievalPipelineOptions { MaxQueries = 3 }, transformer);
            await pipeline.RetrieveAsync(new KnowledgeQuery { QueryText = "How is copper wiring insulated?", KnowledgeBaseId = "owned",
                Filters = new Dictionary<string, string> { ["document_id"] = "allowed" } }, CancellationToken.None);
            Assert.AreEqual(3, source.Queries.Count);
            Assert.AreEqual("How is copper wiring insulated?", source.Queries[0].QueryText);
            Assert.AreEqual("copper insulation", source.Queries[1].QueryText);
            Assert.IsTrue(source.Queries.All(q => q.Filters["document_id"] == "allowed" && q.KnowledgeBaseId == "owned"));
        }
        [TestCase("not json")]
        [TestCase("{\"queries\":[\"one\",\"two\",\"three\"]}")]
        [TestCase("{\"queries\":[{}]}")]
        [TestCase("{\"queries\":[\"\"]}")]
        [TestCase("{\"queries\":[]}")]
        public void InvalidPlannerOutputFails(string output)
        {
            var transform = new LlmQueryTransformProvider(new PlannerProtocol { Text = output });
            Assert.ThrowsAsync<InvalidOperationException>(async () => await transform.TransformAsync("question", 2, CancellationToken.None));
        }
        [Test]
        public void RealOllamaPlansQueriesAndRuntimeRetrievesEvidence()
        {
            Task.Run(async () =>
            {
                string path = Path.Combine(Path.GetTempPath(), "query-planner-" + Guid.NewGuid().ToString("N") + ".txt");
                try
                {
                    File.WriteAllText(path, "Copper wiring uses insulation to prevent electrical contact. Inspect damaged insulation before use.");
                    var node = new WorkflowNode { NodeType = "rag", DocumentPath = path, KnowledgeBaseId = "planner-test",
                        UseModelQueryTransform = true, QueryTransformProviderMode = "ollama", QueryTransformModel = "llama3.2:3b",
                        QueryTransformEndpoint = "http://127.0.0.1:11434", MaxRetrievalQueries = 3, TimeoutSeconds = 90 };
                    using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(100)))
                    {
                        var result = await WorkflowRunner.ExecuteRagNodeAsync(node, "How is copper wiring insulated and checked?", timeout.Token);
                        Assert.AreEqual(KnowledgeRetrievalStatus.Succeeded, result.Status);
                        Assert.IsNotEmpty(result.Evidence);
                        Assert.AreEqual("planner-test", result.Evidence[0].Provenance);
                        StringAssert.Contains("insulation", result.Evidence[0].Content);
                    }
                }
                finally { File.Delete(path); }
            }).GetAwaiter().GetResult();
        }
    }
}
