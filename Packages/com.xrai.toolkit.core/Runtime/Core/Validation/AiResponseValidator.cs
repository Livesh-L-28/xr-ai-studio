using System;
using System.Collections.Generic;
using XRAI.Toolkit.Runtime.Contracts;

namespace XRAI.Toolkit.Runtime.Validation
{
    public sealed class ValidationOutcome
    {
        public bool IsTransportSuccess { get; }
        public bool IsValid { get; }
        public bool BackendReportedVerified { get; }
        public bool IndependentlyVerified { get; }

        [Obsolete("Use BackendReportedVerified; backend flags do not establish independent factual verification.")]
        public bool IsVerifiedAnswer => BackendReportedVerified;

        public IReadOnlyList<string> Issues { get; }

        public ValidationOutcome(
            bool isTransportSuccess,
            bool isValid,
            bool backendReportedVerified,
            IReadOnlyList<string> issues,
            bool independentlyVerified = false)
        {
            IsTransportSuccess = isTransportSuccess;
            IsValid = isValid;
            BackendReportedVerified = backendReportedVerified;
            IndependentlyVerified = independentlyVerified;
            Issues = issues;
        }
    }

    /// <summary>
    /// Deterministic local schema, version, and correlation validator.
    /// Distinguishes transport success, schema validity, backend-reported verification, and independent verification.
    /// </summary>
    public static class AiResponseValidator
    {
        public const string SupportedContractVersion = "1.0";

        public static ValidationOutcome Validate(
            AiQueryRequest request,
            AiQueryResponse response,
            bool isTransportSuccess = true,
            bool requireSessionCorrelation = false,
            bool requireContextCorrelation = false)
        {
            var issues = new List<string>();

            if (request == null)
            {
                issues.Add("Request is null.");
                return new ValidationOutcome(isTransportSuccess, false, false, issues);
            }

            if (response == null)
            {
                issues.Add("Response is null.");
                return new ValidationOutcome(isTransportSuccess, false, false, issues);
            }

            if (!string.Equals(response.ContractVersion, SupportedContractVersion, StringComparison.Ordinal))
            {
                issues.Add($"Unsupported contract_version '{response.ContractVersion}'. Expected '{SupportedContractVersion}'.");
            }

            if (string.IsNullOrWhiteSpace(response.RequestId))
            {
                issues.Add("Missing required field 'request_id'.");
            }
            else if (!string.Equals(response.RequestId, request.RequestId, StringComparison.Ordinal))
            {
                issues.Add($"Request correlation mismatch: expected '{request.RequestId}', got '{response.RequestId}'.");
            }

            // SessionId correlation: optional in external payloads unless requireSessionCorrelation is true,
            // but if both are present they MUST match, and an unexpected session_id on a sessionless request is rejected.
            if (requireSessionCorrelation && !string.IsNullOrWhiteSpace(request.SessionId) && string.IsNullOrWhiteSpace(response.SessionId))
            {
                issues.Add("Missing required correlation field 'session_id'.");
            }
            else if (!string.IsNullOrWhiteSpace(response.SessionId) &&
                     !string.Equals(response.SessionId, request.SessionId, StringComparison.Ordinal))
            {
                issues.Add($"Session correlation mismatch: expected '{request.SessionId}', got '{response.SessionId}'.");
            }

            if (requireContextCorrelation && !string.IsNullOrWhiteSpace(request.Context?.ContextId) && string.IsNullOrWhiteSpace(response.ContextId))
            {
                issues.Add("Missing required correlation field 'context_id'.");
            }
            else if (!string.IsNullOrWhiteSpace(request.Context?.ContextId) &&
                     !string.IsNullOrWhiteSpace(response.ContextId) &&
                     !string.Equals(response.ContextId, request.Context.ContextId, StringComparison.Ordinal))
            {
                issues.Add($"Context correlation mismatch: expected '{request.Context.ContextId}', got '{response.ContextId}'.");
            }

            if (response.Status == AiRequestStatus.Succeeded)
            {
                if (string.IsNullOrWhiteSpace(response.Answer))
                {
                    issues.Add("Response status is Succeeded but 'answer' is empty.");
                }
            }
            else if (response.Status == AiRequestStatus.ClarificationRequired)
            {
                if (string.IsNullOrWhiteSpace(response.ClarificationQuestion) && string.IsNullOrWhiteSpace(response.Answer))
                {
                    issues.Add("Response status is ClarificationRequired but both 'clarification_question' and 'answer' are empty.");
                }
            }
            else if (response.Error == null || string.IsNullOrWhiteSpace(response.Error.Message))
            {
                issues.Add($"Response status '{response.Status}' requires a structured error message.");
            }

            if (response.Citations != null)
            {
                for (int i = 0; i < response.Citations.Count; i++)
                {
                    AiCitation citation = response.Citations[i];
                    if (citation == null || string.IsNullOrWhiteSpace(citation.ChunkId))
                    {
                        issues.Add($"Citation at index {i} is missing 'chunk_id'.");
                    }
                }
            }

            bool isValid = issues.Count == 0;
            bool backendVerified = isValid
                && response.Status == AiRequestStatus.Succeeded
                && response.BackendVerified
                && string.Equals(response.VerificationStatus, "verified", StringComparison.OrdinalIgnoreCase);

            return new ValidationOutcome(isTransportSuccess, isValid, backendVerified, issues, independentlyVerified: false);
        }
    }
}
