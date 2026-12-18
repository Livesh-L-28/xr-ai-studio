using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using XRAI.Toolkit.Runtime.Contracts;

namespace XRAI.Toolkit.Runtime.Evaluation
{
    [Serializable]
    public sealed class ParameterConstraint
    {
        public string ParameterName { get; set; } = string.Empty;
        public double? MinNumeric { get; set; }
        public double? MaxNumeric { get; set; }
        public List<string> AllowedValues { get; set; } = new List<string>();
    }

    [Serializable]
    public sealed class ProposedAction
    {
        [JsonProperty("action_id")] public string ActionId { get; set; } = string.Empty;
        [JsonProperty("target_object_id")] public string TargetObjectId { get; set; } = string.Empty;
        [JsonProperty("parameters")] public Dictionary<string, string> Parameters { get; set; } = new Dictionary<string, string>();
    }

    [Serializable]
    public sealed class EvaluationProfile
    {
        public string ProfileId { get; set; } = "default";
        public string Domain { get; set; } = "generic";
        public List<string> AllowedActions { get; set; } = new List<string>();
        public List<string> AllowedTargetObjects { get; set; } = new List<string>();
        public List<ParameterConstraint> ParameterConstraints { get; set; } = new List<ParameterConstraint>();
        public Dictionary<string, string> RequiredPreconditions { get; set; } = new Dictionary<string, string>();
        public Dictionary<string, string> ExpectedStateConditions { get; set; } = new Dictionary<string, string>();
    }

    [Serializable]
    public sealed class EvaluationTestCase
    {
        public string TestCaseId { get; set; } = string.Empty;
        public string Domain { get; set; } = "generic";
        public string EvaluationMode { get; set; } = "deterministic"; // deterministic | mock | live
        public string Question { get; set; } = string.Empty;
        public string ExpectedIntent { get; set; } = string.Empty;
        public string ExpectedResult { get; set; } = "Succeeded";
        public ProposedAction ProposedAction { get; set; }
        public Dictionary<string, string> ObservedState { get; set; } = new Dictionary<string, string>();
    }

    [Serializable]
    public sealed class EvaluationMetric
    {
        public string Name { get; set; } = string.Empty;
        public double Value { get; set; }
        public int Numerator { get; set; }
        public int Denominator { get; set; }
    }

    [Serializable]
    public sealed class EvaluationResult
    {
        public string TestCaseId { get; set; } = string.Empty;
        public string Domain { get; set; } = string.Empty;
        public string EvaluationMode { get; set; } = string.Empty;
        public string Provider { get; set; } = string.Empty;
        public string RequestId { get; set; } = string.Empty;
        public string ExpectedResult { get; set; } = string.Empty;
        public string ActualResult { get; set; } = string.Empty;
        public bool Passed { get; set; }
        public string FailureReason { get; set; } = string.Empty;
        public bool SchemaValid { get; set; }
        public string CitationStatus { get; set; } = "none";
        public string ActionValidationStatus { get; set; } = "none";
        public string StateVerificationStatus { get; set; } = "unverified";
        public double LatencyMs { get; set; }
        public bool? HasLatency { get; set; }
        public bool Skipped { get; set; }
        public bool Blocked { get; set; }
        public bool? IntentMatched { get; set; }
        public bool? CitationsResolved { get; set; }
        public bool? ActionRejectedAsExpected { get; set; }
        public bool FalseCompletion { get; set; }
        public bool? ProcedureCompleted { get; set; }
        public DateTime TimestampUtc { get; set; } = DateTime.UtcNow;
        public string ResponseOrigin { get; set; } = string.Empty;
    }

    [Serializable]
    public sealed class SopPreconditionResult
    {
        public string SopId { get; set; } = string.Empty;
        public bool Satisfied { get; set; }
        public List<string> UnmetPreconditions { get; set; } = new List<string>();
        public string Source { get; set; } = "local_deterministic";
    }

    public interface ISopPreconditionEvaluator
    {
        Task<SopPreconditionResult> EvaluateAsync(string sopId, IReadOnlyDictionary<string, string> observedState, CancellationToken cancellationToken);
    }

    public interface IEvaluator
    {
        string Name { get; }
        EvaluationResult Evaluate(EvaluationTestCase testCase, EvaluationProfile profile, AiQueryRequest request, AiQueryResponse response);
    }
}
