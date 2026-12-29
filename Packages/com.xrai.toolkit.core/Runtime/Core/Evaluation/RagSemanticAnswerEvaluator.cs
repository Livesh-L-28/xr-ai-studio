using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Workflow;

namespace XRAI.Toolkit.Runtime.Evaluation
{
    [Serializable]
    public sealed class RagRequiredFact
    {
        public string FactId = string.Empty;
        public List<string> AcceptedPhrases = new List<string>();
    }

    public sealed class RagSemanticAnswerEvaluation
    {
        public string CaseId { get; internal set; } = string.Empty;
        public bool Passed { get; internal set; }
        public double AnswerSimilarity { get; internal set; }
        public double EvidenceSupportSimilarity { get; internal set; }
        public double SimilarityThreshold { get; internal set; }
        public bool SemanticAnswerCorrect { get; internal set; }
        public bool EvidenceSupportsReference { get; internal set; }
        public bool EvidenceSupportsRequiredFacts { get; internal set; }
        public bool CitationsResolve { get; internal set; }
        public List<string> MissingRequiredFacts { get; } = new List<string>();
        public List<string> FailureReasons { get; } = new List<string>();
    }

    /// <summary>
    /// Evaluates RAG answer meaning against a reference using an embedding provider, checks explicitly
    /// required facts in both the answer and retrieved sources, and validates citations independently.
    /// Citation presence alone can never make an answer pass.
    /// </summary>
    public static class RagSemanticAnswerEvaluator
    {
        private const int MaxEvaluationTextCharacters = 32000;
        private const int MaxRetrievedEvidenceItems = 64;
        private const int MaxRequiredFacts = 64;
        private const int MaxSegmentsPerText = 16;

        public static async Task<RagSemanticAnswerEvaluation> EvaluateAsync(string caseId, string referenceAnswer,
            AiQueryResponse response, KnowledgeRetrievalResult retrieval, IEmbeddingProvider embeddings,
            double minimumSimilarity = 0.78, IReadOnlyList<RagRequiredFact> requiredFacts = null,
            CancellationToken cancellationToken = default)
        {
            if (embeddings == null) throw new ArgumentNullException(nameof(embeddings));
            var result = new RagSemanticAnswerEvaluation { CaseId = caseId ?? string.Empty, SimilarityThreshold = minimumSimilarity };
            if (double.IsNaN(minimumSimilarity) || double.IsInfinity(minimumSimilarity) || minimumSimilarity < 0 || minimumSimilarity > 1)
                throw new ArgumentOutOfRangeException(nameof(minimumSimilarity), "Similarity threshold must be between zero and one.");
            if (string.IsNullOrWhiteSpace(referenceAnswer)) result.FailureReasons.Add("Reference answer is empty.");
            if (response == null || response.Status != AiRequestStatus.Succeeded || string.IsNullOrWhiteSpace(response.Answer))
                result.FailureReasons.Add("Model did not return a successful nonempty answer.");
            if (referenceAnswer != null && referenceAnswer.Length > MaxEvaluationTextCharacters)
                result.FailureReasons.Add("Reference answer exceeds the semantic evaluation text limit.");
            if (response?.Answer != null && response.Answer.Length > MaxEvaluationTextCharacters)
                result.FailureReasons.Add("Model answer exceeds the semantic evaluation text limit.");
            if (requiredFacts != null && requiredFacts.Count > MaxRequiredFacts)
                throw new ArgumentException("Semantic RAG evaluation supports at most 64 required facts.", nameof(requiredFacts));
            if (result.FailureReasons.Count == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                float[] expected = await embeddings.EmbedAsync(referenceAnswer, cancellationToken).ConfigureAwait(false);
                float[] actual = await embeddings.EmbedAsync(response.Answer, cancellationToken).ConfigureAwait(false);
                result.AnswerSimilarity = await MaxSegmentSimilarityAsync(expected, response.Answer, actual, embeddings, cancellationToken).ConfigureAwait(false);
                result.SemanticAnswerCorrect = result.AnswerSimilarity >= minimumSimilarity;
                if (!result.SemanticAnswerCorrect) result.FailureReasons.Add("Answer is below the semantic similarity threshold.");

                var evidence = retrieval?.Evidence?.Where(x => x != null && !string.IsNullOrWhiteSpace(x.Content)).ToList()
                    ?? new List<KnowledgeEvidence>();
                if (retrieval == null || !retrieval.Supported || retrieval.Status != KnowledgeRetrievalStatus.Succeeded || evidence.Count == 0)
                {
                    result.FailureReasons.Add("No supported retrieved evidence is available.");
                }
                else if (evidence.Count > MaxRetrievedEvidenceItems || evidence.Any(x => x.Content.Length > MaxEvaluationTextCharacters))
                {
                    result.FailureReasons.Add("Retrieved evidence exceeds semantic evaluation limits.");
                }
                else
                {
                    double max = double.NegativeInfinity;
                    foreach (KnowledgeEvidence item in evidence)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        float[] vector = await embeddings.EmbedAsync(item.Content, cancellationToken).ConfigureAwait(false);
                        max = Math.Max(max, await MaxSegmentSimilarityAsync(expected, item.Content, vector, embeddings, cancellationToken).ConfigureAwait(false));
                    }
                    result.EvidenceSupportSimilarity = max;
                    result.EvidenceSupportsRequiredFacts = requiredFacts != null && requiredFacts.Count > 0 && requiredFacts
                        .Where(x => x != null && x.AcceptedPhrases != null && x.AcceptedPhrases.Count > 0)
                        .All(x => evidence.Any(ev => ContainsAccepted(ev.Content, x.AcceptedPhrases)));
                    result.EvidenceSupportsReference = max >= minimumSimilarity || result.EvidenceSupportsRequiredFacts;
                    if (!result.EvidenceSupportsReference) result.FailureReasons.Add("Retrieved evidence does not semantically support the reference answer or contain all required reference facts.");
                }

                if (requiredFacts != null)
                {
                    foreach (RagRequiredFact fact in requiredFacts)
                    {
                        if (fact == null || fact.AcceptedPhrases == null || fact.AcceptedPhrases.Count == 0) continue;
                        bool inAnswer = ContainsAccepted(response.Answer, fact.AcceptedPhrases);
                        bool inEvidence = evidence.Any(x => ContainsAccepted(x.Content, fact.AcceptedPhrases));
                        if (!inAnswer || !inEvidence)
                        {
                            string id = string.IsNullOrWhiteSpace(fact.FactId) ? "required fact" : fact.FactId;
                            result.MissingRequiredFacts.Add(id);
                            result.FailureReasons.Add("Required fact is absent from the answer or retrieved evidence: " + id + ".");
                        }
                    }
                }
            }

            CitationValidationReport citations = KnowledgeCitationValidator.Validate(response, retrieval);
            result.CitationsResolve = citations.EvidenceRetrieved && citations.CitationStructureValid && citations.CitationsResolveToEvidence && !citations.HasDuplicateCitations;
            if (!result.CitationsResolve) result.FailureReasons.Add("Citations are missing, duplicated, or do not resolve to retrieved evidence.");
            result.Passed = result.SemanticAnswerCorrect && result.EvidenceSupportsReference && result.MissingRequiredFacts.Count == 0 && result.CitationsResolve;
            return result;
        }

        private static async Task<double> MaxSegmentSimilarityAsync(float[] expected, string text, float[] wholeText,
            IEmbeddingProvider embeddings, CancellationToken cancellationToken)
        {
            double max = Cosine(expected, wholeText);
            if (string.IsNullOrWhiteSpace(text)) return max;
            string[] segments = text.Split(new[] { '.', '!', '?', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
            int evaluated = 0;
            foreach (string segment in segments)
            {
                string candidate = segment.Trim();
                if (candidate.Length < 12) continue;
                if (evaluated++ >= MaxSegmentsPerText) break;
                cancellationToken.ThrowIfCancellationRequested();
                float[] vector = await embeddings.EmbedAsync(candidate, cancellationToken).ConfigureAwait(false);
                max = Math.Max(max, Cosine(expected, vector));
            }
            return max;
        }

        private static bool ContainsAccepted(string text, IReadOnlyList<string> phrases)
            => !string.IsNullOrEmpty(text) && phrases.Any(p => !string.IsNullOrWhiteSpace(p) && text.IndexOf(p.Trim(), StringComparison.OrdinalIgnoreCase) >= 0);

        private static double Cosine(float[] left, float[] right)
        {
            if (left == null || right == null || left.Length == 0 || left.Length != right.Length) return 0;
            double dot = 0, leftNorm = 0, rightNorm = 0;
            for (int i = 0; i < left.Length; i++)
            {
                if (float.IsNaN(left[i]) || float.IsInfinity(left[i]) || float.IsNaN(right[i]) || float.IsInfinity(right[i])) return 0;
                dot += left[i] * right[i]; leftNorm += left[i] * left[i]; rightNorm += right[i] * right[i];
            }
            if (leftNorm <= 0 || rightNorm <= 0) return 0;
            return Math.Max(-1, Math.Min(1, dot / (Math.Sqrt(leftNorm) * Math.Sqrt(rightNorm))));
        }
    }

    [Serializable]
    public sealed class RagSemanticEvaluationCase
    {
        public string CaseId = string.Empty;
        public string Question = string.Empty;
        public string ReferenceAnswer = string.Empty;
        public List<RagRequiredFact> RequiredFacts = new List<RagRequiredFact>();
    }

    public sealed class RagSemanticEvaluationOutcome
    {
        public string CaseId = string.Empty;
        public string Question = string.Empty;
        public string ActualAnswer = string.Empty;
        public bool WorkflowSucceeded;
        public RagSemanticAnswerEvaluation Evaluation;
        public string WorkflowFailure = string.Empty;
    }

    public sealed class RagSemanticEvaluationDatasetReport
    {
        public string WorkflowName = string.Empty;
        public int Total;
        public int Passed;
        public List<RagSemanticEvaluationOutcome> Outcomes = new List<RagSemanticEvaluationOutcome>();
        public string ToJson() => Newtonsoft.Json.JsonConvert.SerializeObject(this, Newtonsoft.Json.Formatting.Indented);
    }

    /// <summary>Executes an actual workflow for each reference-answer case, then evaluates answer semantics and grounding.</summary>
    public static class RagSemanticEvaluationDatasetRunner
    {
        public static Task<RagSemanticEvaluationDatasetReport> RunAsync(WorkflowGraph graph,
            IReadOnlyList<RagSemanticEvaluationCase> cases, IEmbeddingProvider embeddings,
            double minimumSimilarity = 0.78, CancellationToken cancellationToken = default)
            => RunAsync(graph, cases, embeddings, minimumSimilarity,
                (workflow, question, token) => WorkflowRunner.ExecuteAsync(workflow, question, cancellationToken: token), cancellationToken);

        public static async Task<RagSemanticEvaluationDatasetReport> RunAsync(WorkflowGraph graph,
            IReadOnlyList<RagSemanticEvaluationCase> cases, IEmbeddingProvider embeddings, double minimumSimilarity,
            Func<WorkflowGraph, string, CancellationToken, Task<WorkflowExecutionResult>> execute,
            CancellationToken cancellationToken = default)
        {
            if (graph == null) throw new ArgumentNullException(nameof(graph));
            if (cases == null || cases.Count == 0) throw new ArgumentException("RAG evaluation dataset must contain cases.", nameof(cases));
            if (embeddings == null) throw new ArgumentNullException(nameof(embeddings));
            if (execute == null) throw new ArgumentNullException(nameof(execute));
            var report = new RagSemanticEvaluationDatasetReport { WorkflowName = graph.WorkflowName };
            foreach (RagSemanticEvaluationCase test in cases)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (test == null || string.IsNullOrWhiteSpace(test.CaseId) || string.IsNullOrWhiteSpace(test.Question) || string.IsNullOrWhiteSpace(test.ReferenceAnswer))
                    throw new ArgumentException("Every semantic RAG case requires an ID, question and reference answer.", nameof(cases));
                WorkflowExecutionResult run;
                try { run = await execute(graph, test.Question, cancellationToken).ConfigureAwait(false); }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
                catch (Exception)
                {
                    run = new WorkflowExecutionResult { Succeeded = false, ErrorMessage = "Workflow execution failed; inspect its trace and diagnostics." };
                }
                var outcome = new RagSemanticEvaluationOutcome
                {
                    CaseId = test.CaseId,
                    Question = test.Question,
                    ActualAnswer = run?.Answer ?? string.Empty,
                    WorkflowSucceeded = run != null && run.Succeeded,
                    WorkflowFailure = run?.ErrorMessage ?? "Workflow returned no result."
                };
                var response = new AiQueryResponse
                {
                    Status = outcome.WorkflowSucceeded ? AiRequestStatus.Succeeded : AiRequestStatus.Failed,
                    Answer = outcome.ActualAnswer
                };
                var evidence = run?.Citations ?? new List<KnowledgeEvidence>();
                var retrieval = new KnowledgeRetrievalResult
                {
                    Supported = true,
                    Status = evidence.Count > 0 ? KnowledgeRetrievalStatus.Succeeded : KnowledgeRetrievalStatus.Empty,
                    Evidence = new List<KnowledgeEvidence>(evidence)
                };
                foreach (KnowledgeEvidence item in evidence)
                    if (item != null && !string.IsNullOrWhiteSpace(item.ChunkId))
                        response.Citations.Add(new AiCitation { ChunkId = item.ChunkId, SourceId = item.DocumentId, SectionTitle = item.SourceTitle, PageLabel = item.PageLabel });
                try
                {
                    outcome.Evaluation = await RagSemanticAnswerEvaluator.EvaluateAsync(test.CaseId, test.ReferenceAnswer,
                        response, retrieval, embeddings, minimumSimilarity, test.RequiredFacts, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
                catch (Exception)
                {
                    outcome.Evaluation = new RagSemanticAnswerEvaluation { CaseId = test.CaseId, Passed = false };
                    outcome.Evaluation.FailureReasons.Add("Semantic embedding evaluation failed; check the configured provider and diagnostics.");
                }
                report.Total++;
                if (outcome.Evaluation.Passed) report.Passed++;
                report.Outcomes.Add(outcome);
            }
            return report;
        }
    }

}
