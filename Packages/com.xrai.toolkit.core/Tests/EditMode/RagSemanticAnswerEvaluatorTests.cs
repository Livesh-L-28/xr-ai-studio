using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Evaluation;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Workflow;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class RagSemanticAnswerEvaluatorTests
    {
        private const string Reference = "Econo Power reduces peak electrical consumption by 20 percent.";
        private static KnowledgeEvidence Evidence(string content = Reference)
            => new KnowledgeEvidence { DocumentId = "doc-1", ChunkId = "chunk-1", SourceTitle = "manual.txt", Content = content };
        private static KnowledgeRetrievalResult Retrieved(params KnowledgeEvidence[] evidence)
            => new KnowledgeRetrievalResult { Supported = true, Status = KnowledgeRetrievalStatus.Succeeded, Evidence = new List<KnowledgeEvidence>(evidence) };
        private static AiQueryResponse Response(string answer, params string[] chunks)
        {
            var response = new AiQueryResponse { Status = AiRequestStatus.Succeeded, Answer = answer };
            foreach (string chunk in chunks) response.Citations.Add(new AiCitation { ChunkId = chunk, SourceId = "doc-1" });
            return response;
        }
        private static IReadOnlyList<RagRequiredFact> CriticalFact()
            => new[] { new RagRequiredFact { FactId = "energy-reduction", AcceptedPhrases = { "20 percent", "20%", "one fifth" } } };

        [Test]
        public async Task AcceptsSemanticParaphraseWhenCriticalFactAndResolvedCitationArePresent()
        {
            var result = await RagSemanticAnswerEvaluator.EvaluateAsync("rag-1", Reference,
                Response("It cuts electricity use by one fifth.", "chunk-1"), Retrieved(Evidence()), new FakeEmbeddings(), 0.78, CriticalFact());
            Assert.IsTrue(result.Passed, string.Join(" | ", result.FailureReasons));
            Assert.IsTrue(result.SemanticAnswerCorrect);
            Assert.IsTrue(result.EvidenceSupportsReference);
            Assert.IsTrue(result.CitationsResolve);
            Assert.AreEqual(0, result.MissingRequiredFacts.Count);
        }

        [Test]
        public async Task RejectsCitedNonemptyButSemanticallyWrongAnswer()
        {
            var result = await RagSemanticAnswerEvaluator.EvaluateAsync("rag-2", Reference,
                Response("Toner is located on the printer's front panel.", "chunk-1"), Retrieved(Evidence()), new FakeEmbeddings(), 0.78);
            Assert.IsFalse(result.Passed);
            Assert.IsFalse(result.SemanticAnswerCorrect);
            Assert.IsTrue(result.CitationsResolve);
        }

        [Test]
        public async Task RejectsAnswerThatOmitsRequiredNumericFactEvenWhenEmbeddingsAreClose()
        {
            var result = await RagSemanticAnswerEvaluator.EvaluateAsync("rag-3", Reference,
                Response("It reduces peak electrical consumption.", "chunk-1"), Retrieved(Evidence()), new FakeEmbeddings(), 0.78, CriticalFact());
            Assert.IsFalse(result.Passed);
            Assert.IsTrue(result.SemanticAnswerCorrect);
            CollectionAssert.AreEqual(new[] { "energy-reduction" }, result.MissingRequiredFacts);
        }

        [Test]
        public async Task RejectsEvidenceWhenRetrievalStatusIsFailedEvenIfChunksArePresent()
        {
            var retrieval = Retrieved(Evidence());
            retrieval.Status = KnowledgeRetrievalStatus.Failed;
            var result = await RagSemanticAnswerEvaluator.EvaluateAsync("rag-failed-retrieval", Reference,
                Response("It cuts electricity use by one fifth.", "chunk-1"), retrieval, new FakeEmbeddings(), 0.78, CriticalFact());
            Assert.IsFalse(result.Passed);
            Assert.IsFalse(result.EvidenceSupportsReference);
        }

        [Test]
        public async Task RejectsCitationPresenceWhenCitationDoesNotResolve()
        {
            var result = await RagSemanticAnswerEvaluator.EvaluateAsync("rag-4", Reference,
                Response("It cuts electricity use by one fifth.", "missing-chunk"), Retrieved(Evidence()), new FakeEmbeddings(), 0.78, CriticalFact());
            Assert.IsFalse(result.Passed);
            Assert.IsFalse(result.CitationsResolve);
        }

        [Test]
        public async Task DatasetRunnerExecutesWorkflowAndReportsSemanticOutcomePerCase()
        {
            var graph = new WorkflowGraph { WorkflowName = "semantic-rag-eval" };
            var evidence = Evidence();
            int executions = 0;
            var cases = new[] { new RagSemanticEvaluationCase { CaseId = "case-1", Question = "How much power is saved?",
                ReferenceAnswer = Reference, RequiredFacts = new List<RagRequiredFact>(CriticalFact()) } };
            var report = await RagSemanticEvaluationDatasetRunner.RunAsync(graph, cases, new FakeEmbeddings(), 0.78,
                (workflow, question, token) =>
                {
                    executions++;
                    Assert.AreSame(graph, workflow);
                    Assert.AreEqual("How much power is saved?", question);
                    var run = new WorkflowExecutionResult { Succeeded = true, Answer = "It cuts electricity use by one fifth." };
                    run.Citations.Add(evidence);
                    return Task.FromResult(run);
                });
            Assert.AreEqual(1, executions);
            Assert.AreEqual(1, report.Total);
            Assert.AreEqual(1, report.Passed);
            Assert.IsTrue(report.Outcomes[0].Evaluation.Passed);
        }

        [Test]
        public async Task DatasetRunnerRecordsEmbeddingOutageAsFailedCaseAndContinuesWithoutFabricatingScore()
        {
            var graph = new WorkflowGraph { WorkflowName = "semantic-rag-outage" };
            var cases = new[] { new RagSemanticEvaluationCase { CaseId = "outage-case", Question = "question", ReferenceAnswer = Reference } };
            var report = await RagSemanticEvaluationDatasetRunner.RunAsync(graph, cases, new FailingEmbeddings(), 0.78,
                (workflow, question, token) =>
                {
                    var run = new WorkflowExecutionResult { Succeeded = true, Answer = Reference };
                    run.Citations.Add(Evidence());
                    return Task.FromResult(run);
                });
            Assert.AreEqual(1, report.Total);
            Assert.AreEqual(0, report.Passed);
            Assert.IsFalse(report.Outcomes[0].Evaluation.Passed);
            StringAssert.Contains("embedding evaluation failed", string.Join(" | ", report.Outcomes[0].Evaluation.FailureReasons));
        }

        private sealed class FailingEmbeddings : IEmbeddingProvider
        {
            public string ProviderName => "offline";
            public Task<float[]> EmbedAsync(string text, CancellationToken cancellationToken = default)
                => throw new InvalidOperationException("Private endpoint details must not be copied into the report.");
        }

        private sealed class FakeEmbeddings : IEmbeddingProvider
        {
            public string ProviderName => "semantic-eval-test";
            public Task<float[]> EmbedAsync(string text, CancellationToken cancellationToken = default)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string value = (text ?? string.Empty).ToLowerInvariant();
                if (value.Contains("toner") || value.Contains("printer front")) return Task.FromResult(new[] { 0f, 1f, 0f });
                if (value.Contains("reduces peak electrical consumption.")) return Task.FromResult(new[] { 1f, 0f, 0f });
                if (value.Contains("one fifth") || value.Contains("20 percent") || value.Contains("20%")) return Task.FromResult(new[] { 0.96f, 0.12f, 0f });
                if (value.Contains("reduces peak electrical consumption")) return Task.FromResult(new[] { 0.95f, 0.1f, 0f });
                return Task.FromResult(new[] { 0f, 0f, 1f });
            }
        }
    }
}
