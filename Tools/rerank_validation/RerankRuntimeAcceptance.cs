using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Providers;

namespace XRAI.RerankAcceptance
{
    public sealed class RerankRuntimeAcceptance
    {
        private sealed class Credential : ICredentialProvider
        {
            public string GetBearerToken() => Environment.GetEnvironmentVariable("XRAI_RERANK_TOKEN");
        }
        [Test]
        public void ActualCrossEncoderReranksWithCitationIdentityBeforeContextBudget()
        {
            Task.Run(async () =>
            {
                string endpoint = Environment.GetEnvironmentVariable("XRAI_RERANK_TEST_ENDPOINT");
                Assert.IsNotEmpty(endpoint);
                var source = new InMemoryKnowledgeProvider(new[] {
                    new KnowledgeEvidence { DocumentId="germany",ChunkId="shared",SourceTitle="Germany",PageLabel="1",Provenance="geography",Content="Berlin is the capital city of Germany. France is a country in Europe." },
                    new KnowledgeEvidence { DocumentId="france",ChunkId="shared",SourceTitle="France",PageLabel="2",Provenance="geography",Content="Paris is the capital of France, located on the Seine river." }
                });
                var client = new HttpCrossEncoderReranker(endpoint, new Credential());
                var pipeline = new ConfiguredKnowledgeProvider(source,
                    new RetrievalPipelineOptions { RerankCandidateCount=2,MaxContextCharacters=40 },reranker:client);
                var result = await pipeline.RetrieveAsync(new KnowledgeQuery { KnowledgeBaseId="geography",QueryText="What is the capital of France?",TopK=1 },CancellationToken.None);
                Assert.AreEqual(KnowledgeRetrievalStatus.Succeeded,result.Status);
                Assert.AreEqual(1,result.Evidence.Count);
                Assert.AreEqual("france",result.Evidence[0].DocumentId);
                Assert.AreEqual("shared",result.Evidence[0].ChunkId);
                Assert.AreEqual("France",result.Evidence[0].SourceTitle);
                Assert.AreEqual("2",result.Evidence[0].PageLabel);
                Assert.LessOrEqual(result.Evidence[0].Content.Length,40);
                var filtered = await pipeline.RetrieveAsync(new KnowledgeQuery {KnowledgeBaseId="geography",QueryText="capital France",TopK=1,
                    Filters=new Dictionary<string,string>{{"document_id","germany"}}},CancellationToken.None);
                Assert.AreEqual("germany",filtered.Evidence[0].DocumentId);
                var before=Environment.GetEnvironmentVariable("XRAI_RERANK_TOKEN");
                try
                {
                    Environment.SetEnvironmentVariable("XRAI_RERANK_TOKEN","invalid-test-credential");
                    bool rejected=false;
                    try { await client.RerankAsync("capital France",result.Evidence,1,CancellationToken.None); }
                    catch(InvalidOperationException) { rejected=true; }
                    Assert.IsTrue(rejected,"Unauthorized reranking must not fall back silently.");
                }
                finally {Environment.SetEnvironmentVariable("XRAI_RERANK_TOKEN",before);}
                using(var cancelled=new CancellationTokenSource())
                {
                    cancelled.Cancel();
                    bool observed=false;
                    try {await client.RerankAsync("capital France",result.Evidence,1,cancelled.Token);}
                    catch(OperationCanceledException){observed=true;}
                    Assert.IsTrue(observed);
                }
            }).GetAwaiter().GetResult();
        }
    }
}
