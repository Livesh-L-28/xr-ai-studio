using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Workflow;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiAgenticRetrievalTests
    {
        private sealed class Retrieval : IKnowledgeProvider
        {
            public string ProviderName => "Protocol";
            public bool SupportsDirectRetrieval => true;
            public readonly List<KnowledgeQuery> Queries=new List<KnowledgeQuery>();
            public Func<KnowledgeQuery,Task<KnowledgeRetrievalResult>> Run;
            public Task<KnowledgeRetrievalResult> RetrieveAsync(KnowledgeQuery query,CancellationToken ct) {Queries.Add(query);return Run(query);}
        }
        private sealed class Planner : IAiAssistantProvider
        {
            public string ProviderName => "Protocol";
            public readonly Queue<string> Responses=new Queue<string>();
            public Task<AiQueryResponse> QueryAsync(AiQueryRequest query,CancellationToken ct)
                => Task.FromResult(new AiQueryResponse {Status=AiRequestStatus.Succeeded,Answer=Responses.Dequeue()});
        }
        private static KnowledgeRetrievalResult Found(string document="allowed") => new KnowledgeRetrievalResult {Status=KnowledgeRetrievalStatus.Succeeded,
            Evidence=new List<KnowledgeEvidence>{new KnowledgeEvidence {DocumentId=document,ChunkId="1",Content="Copper wiring uses insulation.",SourceTitle="Manual",Provenance="owned"}}};
        [Test]
        public async Task ModelReformulationPreservesScopeAndOnlyReturnsReviewedEvidence()
        {
            var source=new Retrieval();
            source.Run=q=>Task.FromResult(source.Queries.Count==1 ? new KnowledgeRetrievalResult {Status=KnowledgeRetrievalStatus.Empty} : Found());
            var planner=new Planner();
            planner.Responses.Enqueue("{\"sufficient\":false,\"next_query\":\"copper insulation\"}");
            planner.Responses.Enqueue("{\"sufficient\":true,\"next_query\":\"\"}");
            var provider=new AgenticKnowledgeProvider(source,planner,2);
            var result=await provider.RetrieveAsync(new KnowledgeQuery {QueryText="copper wire",KnowledgeBaseId="owned",
                Filters=new Dictionary<string,string>{{"document_id","allowed"}}},CancellationToken.None);
            Assert.AreEqual(KnowledgeRetrievalStatus.Succeeded,result.Status);
            Assert.AreEqual(2,result.RetrievalAttempts);
            Assert.AreEqual("copper insulation",source.Queries[1].QueryText);
            Assert.AreEqual("owned",source.Queries[1].KnowledgeBaseId);
            Assert.AreEqual("allowed",source.Queries[1].Filters["document_id"]);
            Assert.AreEqual("Manual",result.Evidence[0].SourceTitle);
        }
        [Test]
        public async Task ModelCannotDeclareEmptyResultsSufficient()
        {
            var source=new Retrieval {Run=q=>Task.FromResult(new KnowledgeRetrievalResult {Status=KnowledgeRetrievalStatus.Empty})};
            var planner=new Planner();planner.Responses.Enqueue("{\"sufficient\":true,\"next_query\":\"\"}");
            var result=await new AgenticKnowledgeProvider(source,planner,1).RetrieveAsync(new KnowledgeQuery {QueryText="unavailable"},CancellationToken.None);
            Assert.AreEqual(KnowledgeRetrievalStatus.Empty,result.Status);
            Assert.IsEmpty(result.Evidence);
            Assert.AreEqual("INSUFFICIENT_EVIDENCE",result.Error.Code);
        }
        [Test]
        public async Task TotalDeadlineReturnsWhenBackendIgnoresCancellation()
        {
            var pending=new TaskCompletionSource<KnowledgeRetrievalResult>();
            var source=new Retrieval {Run=q=>pending.Task};
            var result=await new AgenticKnowledgeProvider(source,new Planner(),2,TimeSpan.FromMilliseconds(30))
                .RetrieveAsync(new KnowledgeQuery {QueryText="question"},CancellationToken.None);
            Assert.AreEqual(KnowledgeRetrievalStatus.TimedOut,result.Status);
            Assert.IsEmpty(result.Evidence);
            pending.SetException(new InvalidOperationException("late backend failure"));
        }
        [Test]
        public void BackendCannotBroadenDocumentScope()
        {
            var source=new Retrieval {Run=q=>Task.FromResult(Found("private"))};
            var provider=new AgenticKnowledgeProvider(source,new Planner());
            Assert.ThrowsAsync<InvalidOperationException>(async()=>await provider.RetrieveAsync(new KnowledgeQuery {QueryText="copper",
                Filters=new Dictionary<string,string>{{"document_id","allowed"}}},CancellationToken.None));
        }
        [Test]
        public void RealOllamaReviewsRuntimeEvidenceAndMissingEvidenceAbstains()
        {
            Task.Run(async()=>
            {
                string path=Path.Combine(Path.GetTempPath(),"agentic-"+Guid.NewGuid().ToString("N")+".txt");
                try
                {
                    File.WriteAllText(path,"The blue switch controls ventilation.");
                    var node=new WorkflowNode {NodeType="rag",DocumentPath=path,KnowledgeBaseId="live-agentic",EnableAgenticRetrieval=true,
                        AgenticRetrievalAttempts=2,QueryTransformModel="llama3.2:3b",TimeoutSeconds=60};
                    var result=await WorkflowRunner.ExecuteRagNodeAsync(node,"What does the blue switch control?",CancellationToken.None);
                    Assert.AreEqual(KnowledgeRetrievalStatus.Succeeded,result.Status,result.Error?.Message);
                    Assert.IsNotEmpty(result.Evidence);
                    Assert.That(result.RetrievalAttempts,Is.InRange(1,2));
                    var absent=await WorkflowRunner.ExecuteRagNodeAsync(node,"Which zirconium isotope is recommended?",CancellationToken.None);
                    Assert.AreEqual(KnowledgeRetrievalStatus.Empty,absent.Status);
                    Assert.IsEmpty(absent.Evidence);
                }
                finally{File.Delete(path);}
            }).GetAwaiter().GetResult();
        }
    }
}
