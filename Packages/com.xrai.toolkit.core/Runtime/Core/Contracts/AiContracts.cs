using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace XRAI.Toolkit.Runtime.Contracts
{
    [JsonConverter(typeof(StringEnumConverter))]
    public enum AiRequestStatus
    {
        Pending,
        Succeeded,
        ClarificationRequired,
        Failed,
        Cancelled,
        TimedOut,
        ValidationFailed,
        RejectedStale
    }

    [Serializable]
    public sealed class AiGuidanceAction
    {
        [JsonProperty("action_type")]
        public string ActionType { get; set; } = string.Empty;

        [JsonProperty("target_object_id")]
        public string TargetObjectId { get; set; }

        [JsonProperty("display_text")]
        public string DisplayText { get; set; }

        [JsonProperty("evidence_ids")]
        public List<string> EvidenceIds { get; set; } = new List<string>();
    }

    [Serializable]
    public sealed class AiError
    {
        [JsonProperty("code")]
        public string Code { get; set; } = string.Empty;

        [JsonProperty("message")]
        public string Message { get; set; } = string.Empty;

        [JsonProperty("details")]
        public string Details { get; set; }

        [JsonProperty("is_retryable")]
        public bool IsRetryable { get; set; }
    }

    [Serializable]
    public sealed class AiCitation
    {
        [JsonProperty("chunk_id")]
        public string ChunkId { get; set; } = string.Empty;

        [JsonProperty("section_title")]
        public string SectionTitle { get; set; } = string.Empty;

        [JsonProperty("page_label")]
        public string PageLabel { get; set; }

        [JsonProperty("source_id")]
        public string SourceId { get; set; }
    }

    [Serializable]
    public sealed class XrContextSnapshot
    {
        [JsonProperty("contract_version")]
        public string ContractVersion { get; set; } = "1.0";

        [JsonProperty("context_id")]
        public string ContextId { get; set; } = Guid.NewGuid().ToString("N");

        [JsonProperty("captured_at_utc")]
        public DateTime CapturedAtUtc { get; set; } = DateTime.UtcNow;

        [JsonProperty("platform")]
        public string Platform { get; set; } = "VR";

        [JsonProperty("session_id")]
        public string SessionId { get; set; }

        [JsonProperty("process_id")]
        public string ProcessId { get; set; }

        [JsonProperty("step_id")]
        public string StepId { get; set; }

        [JsonProperty("knowledge_base_id")]
        public string KnowledgeBaseId { get; set; }

        [JsonProperty("selected_target_id")]
        public string SelectedTargetId { get; set; }

        [JsonProperty("properties")]
        public Dictionary<string, string> Properties { get; set; } = new Dictionary<string, string>();
    }

    public interface IXrContextProvider
    {
        XrContextSnapshot CaptureContext(string sessionId, string processId, string stepId);
    }

    [Serializable]
    public sealed class AiQueryRequest
    {
        [JsonProperty("contract_version", Required = Required.Always)]
        public string ContractVersion { get; set; } = "1.0";

        [JsonProperty("request_id", Required = Required.Always)]
        public string RequestId { get; set; } = Guid.NewGuid().ToString("N");

        [JsonProperty("session_id")]
        public string SessionId { get; set; }

        [JsonProperty("process_id")]
        public string ProcessId { get; set; }

        [JsonProperty("step_id")]
        public string StepId { get; set; }

        [JsonProperty("knowledge_base_id")]
        public string KnowledgeBaseId { get; set; }

        [JsonProperty("language")]
        public string Language { get; set; } = "en";

        [JsonProperty("question", Required = Required.Always)]
        public string Question { get; set; } = string.Empty;

        [JsonProperty("context")]
        public XrContextSnapshot Context { get; set; }

        [JsonProperty("routing")]
        public AiRoutingHints Routing { get; set; }
    }

    /// <summary>Optional capability and objective constraints for runtime provider routing.</summary>
    [Serializable]
    public sealed class AiRoutingHints
    {
        [JsonProperty("task_type")]
        public string TaskType { get; set; } = string.Empty;

        [JsonProperty("objective")]
        public string Objective { get; set; } = "balanced";

        [JsonProperty("require_vision")]
        public bool RequireVision { get; set; }

        [JsonProperty("require_tool_calling")]
        public bool RequireToolCalling { get; set; }

        [JsonProperty("minimum_quality")]
        public double MinimumQuality { get; set; }

        [JsonProperty("maximum_cost_per_1k_tokens")]
        public double MaximumCostPer1KTokens { get; set; } = double.MaxValue;

        [JsonProperty("maximum_expected_latency_ms")]
        public double MaximumExpectedLatencyMs { get; set; } = double.MaxValue;
    }

    [Serializable]
    public sealed class AiQueryResponse
    {
        [JsonProperty("contract_version", Required = Required.Always)]
        public string ContractVersion { get; set; } = "1.0";

        [JsonProperty("request_id", Required = Required.Always)]
        public string RequestId { get; set; } = string.Empty;

        [JsonProperty("session_id")]
        public string SessionId { get; set; }

        [JsonProperty("context_id")]
        public string ContextId { get; set; }

        [JsonProperty("status", Required = Required.Always)]
        public AiRequestStatus Status { get; set; }

        [JsonProperty("answer")]
        public string Answer { get; set; }

        [JsonProperty("speech_text")]
        public string SpeechText { get; set; }

        [JsonProperty("clarification_question")]
        public string ClarificationQuestion { get; set; }

        [JsonProperty("interpreted_intent")]
        public string InterpretedIntent { get; set; }

        [JsonProperty("context_status")]
        public string ContextStatus { get; set; }

        [JsonProperty("extracted_slots")]
        public Dictionary<string, string> ExtractedSlots { get; set; } = new Dictionary<string, string>();

        [JsonProperty("guidance_actions")]
        public List<AiGuidanceAction> GuidanceActions { get; set; } = new List<AiGuidanceAction>();

        [JsonProperty("citations")]
        public List<AiCitation> Citations { get; set; } = new List<AiCitation>();

        [JsonProperty("response_origin")]
        public string ResponseOrigin { get; set; } = "unknown";

        [JsonProperty("verification_status")]
        public string VerificationStatus { get; set; } = "unverified";

        [JsonProperty("backend_verified")]
        public bool BackendVerified { get; set; }

        [JsonProperty("error")]
        public AiError Error { get; set; }

        [JsonProperty("latency_ms")]
        public double LatencyMs { get; set; }

        // Ollama reports these values in nanoseconds. Providers convert them to
        // milliseconds so diagnostics can separate cold model load from inference.
        [JsonProperty("model_load_duration_ms", NullValueHandling = NullValueHandling.Ignore)]
        public double? ModelLoadDurationMs { get; set; }

        [JsonProperty("prompt_evaluation_duration_ms", NullValueHandling = NullValueHandling.Ignore)]
        public double? PromptEvaluationDurationMs { get; set; }

        [JsonProperty("generation_duration_ms", NullValueHandling = NullValueHandling.Ignore)]
        public double? GenerationDurationMs { get; set; }
    }

    [Serializable]
    public sealed class AiRuntimeConfiguration
    {
        public string EndpointUrl { get; set; } = string.Empty;
        public float TimeoutSeconds { get; set; } = 30f;
        public string KnowledgeBaseId { get; set; }
        public string Language { get; set; } = "en";
        public string ContractVersion { get; set; } = "1.0";
    }

    public readonly struct AiDiagnosticEvent
    {
        public string Source { get; }
        public string Category { get; }
        public string Message { get; }
        public string RequestId { get; }
        public DateTime TimestampUtc { get; }

        public AiDiagnosticEvent(string source, string category, string message, string requestId, DateTime timestampUtc)
        {
            Source = source;
            Category = category;
            Message = message;
            RequestId = requestId;
            TimestampUtc = timestampUtc;
        }
    }

    public interface IAiAssistantProvider
    {
        string ProviderName { get; }
        Task<AiQueryResponse> QueryAsync(AiQueryRequest request, CancellationToken cancellationToken);
    }
}
