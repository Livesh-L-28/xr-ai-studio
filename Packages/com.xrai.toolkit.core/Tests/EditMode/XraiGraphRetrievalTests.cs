using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using NUnit.Framework;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Workflow;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiGraphRetrievalTests
    {
        private static KnowledgeGraphFact Fact(string subject,string obj,string document,string chunk)
            => new KnowledgeGraphFact {Subject=subject,Predicate="links",Object=obj,DocumentId=document,ChunkId=chunk,SourceTitle=document,PageLabel="1"};
        [Test]
        public async Task RuntimeNeighborhoodReturnsAttributedTwoHopEvidence()
        {
            var provider=new GraphKnowledgeProvider(new[] {Fact("alpha","beta","manual","1"),Fact("beta","gamma","manual","2"),Fact("delta","epsilon","other","3")},"graph",2);
            var result=await provider.RetrieveAsync(new KnowledgeQuery {KnowledgeBaseId="graph",QueryText="Where does alpha link?",TopK=4},CancellationToken.None);
            Assert.AreEqual(2,result.Evidence.Count);
            StringAssert.Contains("gamma",result.Evidence[1].Content);
            Assert.AreEqual("manual",result.Evidence[1].DocumentId);
            Assert.AreEqual("2",result.Evidence[1].ChunkId);
            Assert.AreEqual("graph",result.Evidence[1].Provenance);
        }
        [Test]
        public async Task FilteredPrivateEdgesCannotSeedOrConnectPublicTraversal()
        {
            var provider=new GraphKnowledgeProvider(new[] {Fact("alpha","beta","private","1"),Fact("beta","gamma","public","2")},"graph",2);
            var result=await provider.RetrieveAsync(new KnowledgeQuery {KnowledgeBaseId="graph",QueryText="alpha",TopK=4,
                Filters=new Dictionary<string,string>{{"document_id","public"}}},CancellationToken.None);
            Assert.IsEmpty(result.Evidence);
        }
        [Test]
        public async Task SavedWorkflowUsesActualGraphFileAndRejectsWrongCollection()
        {
            string path=Path.Combine(Path.GetTempPath(),"graph-"+Guid.NewGuid().ToString("N")+".json");
            try
            {
                File.WriteAllText(path,JsonConvert.SerializeObject(new[]{Fact("alpha","beta","manual","1"),Fact("beta","gamma","manual","2")}));
                var graph=new WorkflowGraph();
                graph.Nodes.Add(new WorkflowNode {NodeType="rag",RetrievalMode="graph",DocumentPath=path,KnowledgeBaseId="graph",GraphMaximumHops=2});
                var reloaded=WorkflowGraph.FromJson(graph.ToJson()).Nodes[0];
                var result=await WorkflowRunner.ExecuteRagNodeAsync(reloaded,"alpha",CancellationToken.None);
                Assert.AreEqual(2,result.Evidence.Count);
                var provider=GraphKnowledgeProvider.FromJsonFile(path,"graph");
                Assert.AreEqual(KnowledgeRetrievalStatus.Empty,(await provider.RetrieveAsync(new KnowledgeQuery {KnowledgeBaseId="other",QueryText="alpha"},CancellationToken.None)).Status);
            }
            finally {File.Delete(path);}
        }
        [Test]
        public void MissingSourceIdentityIsNotAcceptedAsEvidence()
            => Assert.Throws<ArgumentException>(()=>new GraphKnowledgeProvider(new[]{new KnowledgeGraphFact {Subject="alpha",Predicate="links",Object="beta"}},"graph"));
        [Test]
        public void CancellationStopsGraphBeforeTraversal()
        {
            var provider=new GraphKnowledgeProvider(new[]{Fact("alpha","beta","manual","1")},"graph");
            using(var cancelled=new CancellationTokenSource())
            {
                cancelled.Cancel();
                Assert.Throws<OperationCanceledException>(()=>provider.RetrieveAsync(new KnowledgeQuery {QueryText="alpha"},cancelled.Token));
            }
        }
    }
}
