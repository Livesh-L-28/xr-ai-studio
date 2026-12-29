using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Workflow;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiConfiguredRetrievalTests
    {
        [Test]
        public async Task LocalFiltersApplyBeforeTopKAndUnknownFieldsDeny()
        {
            var provider = new InMemoryKnowledgeProvider(new[] {
                new KnowledgeEvidence { DocumentId = "private", ChunkId = "1", Content = "copper wiring insulation" },
                new KnowledgeEvidence { DocumentId = "allowed", ChunkId = "1", Content = "copper" }
            });
            var query = new KnowledgeQuery { QueryText = "copper wiring", TopK = 1,
                Filters = new Dictionary<string, string> { ["document_id"] = "allowed" } };
            var result = await provider.RetrieveAsync(query, CancellationToken.None);
            Assert.AreEqual(1, result.Evidence.Count);
            Assert.AreEqual("allowed", result.Evidence[0].DocumentId);
            query.Filters = new Dictionary<string, string> { ["unknown_permission"] = "allowed" };
            Assert.AreEqual(KnowledgeRetrievalStatus.Empty, (await provider.RetrieveAsync(query, CancellationToken.None)).Status);
        }

        [Test]
        public async Task ExpansionDeduplicatesByDocumentAndChunkAndPreservesCitationFields()
        {
            var source = new InMemoryKnowledgeProvider(new[] {
                new KnowledgeEvidence { DocumentId = "one", ChunkId = "same", Content = "copper wiring", SourceTitle = "First", PageLabel = "2", Provenance = "kb" },
                new KnowledgeEvidence { DocumentId = "two", ChunkId = "same", Content = "copper glass", SourceTitle = "Second", PageLabel = "3", Provenance = "kb" }
            });
            var pipeline = new ConfiguredKnowledgeProvider(source, new RetrievalPipelineOptions {
                ExpandQuery = true, LexicalReranking = true, MaxQueries = 3, MaxContextCharacters = 18 });
            var result = await pipeline.RetrieveAsync(new KnowledgeQuery { KnowledgeBaseId = "kb", QueryText = "what is copper wiring", TopK = 5 }, CancellationToken.None);
            Assert.AreEqual(2, result.Evidence.Count);
            Assert.AreEqual("one", result.Evidence[0].DocumentId);
            Assert.AreEqual("two", result.Evidence[1].DocumentId);
            Assert.AreEqual("First", result.Evidence[0].SourceTitle);
            Assert.AreEqual("2", result.Evidence[0].PageLabel);
            Assert.AreEqual("kb", result.Evidence[1].Provenance);
            Assert.AreEqual(18, result.Evidence[0].Content.Length + result.Evidence[1].Content.Length);
        }

        [Test]
        public void CancellationAndFilterViolationReturnNoPartialEvidence()
        {
            var source = new IgnoringFilterProvider();
            var pipeline = new ConfiguredKnowledgeProvider(source, new RetrievalPipelineOptions());
            var query = new KnowledgeQuery { QueryText = "secret", Filters = new Dictionary<string, string> { ["document_id"] = "allowed" } };
            Assert.ThrowsAsync<InvalidOperationException>(async () => await pipeline.RetrieveAsync(query, CancellationToken.None));
            using (var cts = new CancellationTokenSource())
            {
                cts.Cancel();
                Assert.CatchAsync<OperationCanceledException>(async () => await pipeline.RetrieveAsync(query, cts.Token));
            }
        }

        [Test]
        public async Task WorkflowRoundtripExecutesFiltersAndBudget()
        {
            string path = Path.Combine(Path.GetTempPath(), "xrai-retrieval-" + Guid.NewGuid().ToString("N") + ".txt");
            try
            {
                File.WriteAllText(path, "Copper wiring requires insulation. Copper is a conductor.");
                var node = new WorkflowNode { NodeType = "rag", DocumentPath = path, KnowledgeBaseId = "test",
                    ExpandRetrievalQuery = true, LexicalReranking = true, MaxEvidenceCharacters = 12 };
                var graph = new WorkflowGraph();
                graph.Nodes.Add(node);
                var saved = WorkflowGraph.FromJson(graph.ToJson()).Nodes[0];
                Assert.IsTrue(saved.ExpandRetrievalQuery);
                var result = await WorkflowRunner.ExecuteRagNodeAsync(saved, "copper", CancellationToken.None);
                Assert.AreEqual(KnowledgeRetrievalStatus.Succeeded, result.Status);
                Assert.AreEqual(12, result.Evidence[0].Content.Length);
                saved.RetrievalFiltersJson = "{\"document_id\":\"absent\"}";
                Assert.AreEqual(KnowledgeRetrievalStatus.Empty, (await WorkflowRunner.ExecuteRagNodeAsync(saved, "copper", CancellationToken.None)).Status);
                saved.RetrievalFiltersJson = "null";
                Assert.ThrowsAsync<ArgumentException>(async () => await WorkflowRunner.ExecuteRagNodeAsync(saved, "copper", CancellationToken.None));
            }
            finally { File.Delete(path); }
        }

        [Test]
        public void FusionDoesNotMergeIdenticalChunkIdsFromDifferentDocuments()
        {
            var items = new[] {
                new RankedEvidenceItem { DocumentId = "a", ChunkId = "1", Content = "copper" },
                new RankedEvidenceItem { DocumentId = "b", ChunkId = "1", Content = "glass" }
            };
            var result = HybridRetrievalAndRrfService.FuseReciprocalRank(items, null);
            Assert.AreEqual(2, result.Items.Count);
            Assert.AreEqual("a", result.Items[0].DocumentId);
            Assert.AreEqual("b", result.Items[1].DocumentId);
        }

        [Test]
        public async Task RepeatedAgenticHitsCannotCreateFalseEvidenceSufficiency()
        {
            var item = new RankedEvidenceItem { DocumentId = "a", ChunkId = "1", Content = "copper" };
            var result = await AgenticRagController.RetrieveUntilSufficientAsync("copper", 3,
                (q, attempt, ct) => Task.FromResult<IReadOnlyList<RankedEvidenceItem>>(new[] { item }), 2);
            Assert.IsFalse(result.SufficientEvidence);
            Assert.AreEqual(3, result.RetrievalAttempts);
            Assert.AreEqual(1, result.Evidence.Count);
        }

        private sealed class IgnoringFilterProvider : IKnowledgeProvider
        {
            public string ProviderName => "IgnoringFilters";
            public bool SupportsDirectRetrieval => true;
            public Task<KnowledgeRetrievalResult> RetrieveAsync(KnowledgeQuery query, CancellationToken ct) => Task.FromResult(
                new KnowledgeRetrievalResult { Status = KnowledgeRetrievalStatus.Succeeded,
                    Evidence = new List<KnowledgeEvidence> { new KnowledgeEvidence { DocumentId = "private", ChunkId = "1", Content = "secret" } } });
        }
    }
}
