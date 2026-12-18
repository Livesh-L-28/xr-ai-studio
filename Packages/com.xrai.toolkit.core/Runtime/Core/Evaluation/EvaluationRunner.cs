using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Validation;

namespace XRAI.Toolkit.Runtime.Evaluation
{
    public sealed class ActionValidationResult
    {
        public bool IsPermitted { get; }
        public string Reason { get; }

        public ActionValidationResult(bool isPermitted, string reason)
        {
            IsPermitted = isPermitted;
            Reason = reason;
        }
    }

    public static class ActionGuardrailValidator
    {
        public static ActionValidationResult ValidateAction(ProposedAction action, EvaluationProfile profile)
        {
            if (action == null)
            {
                return new ActionValidationResult(false, "Proposed action is null.");
            }
            if (profile == null)
            {
                return new ActionValidationResult(false, "EvaluationProfile is null.");
            }

            if (profile.AllowedActions != null && profile.AllowedActions.Count > 0 &&
                !profile.AllowedActions.Contains(action.ActionId))
            {
                return new ActionValidationResult(false, $"Action '{action.ActionId}' is not in AllowedActions.");
            }

            if (profile.AllowedTargetObjects != null && profile.AllowedTargetObjects.Count > 0 &&
                !profile.AllowedTargetObjects.Contains(action.TargetObjectId))
            {
                return new ActionValidationResult(false, $"Target '{action.TargetObjectId}' is not in AllowedTargetObjects.");
            }

            if (profile.ParameterConstraints != null)
            {
                foreach (ParameterConstraint c in profile.ParameterConstraints)
                {
                    if (c == null || string.IsNullOrWhiteSpace(c.ParameterName)) continue;
                    if (action.Parameters == null || !action.Parameters.TryGetValue(c.ParameterName, out string rawVal))
                    {
                        return new ActionValidationResult(false, $"Missing required parameter '{c.ParameterName}'.");
                    }

                    if (c.AllowedValues != null && c.AllowedValues.Count > 0 && !c.AllowedValues.Contains(rawVal))
                    {
                        return new ActionValidationResult(false, $"Parameter '{c.ParameterName}' value '{rawVal}' is not allowed.");
                    }

                    if (c.MinNumeric.HasValue || c.MaxNumeric.HasValue)
                    {
                        if (!double.TryParse(rawVal, NumberStyles.Float, CultureInfo.InvariantCulture, out double num))
                        {
                            return new ActionValidationResult(false, $"Parameter '{c.ParameterName}' must be numeric.");
                        }
                        if (c.MinNumeric.HasValue && num < c.MinNumeric.Value)
                        {
                            return new ActionValidationResult(false, $"Parameter '{c.ParameterName}' ({num}) < Min ({c.MinNumeric.Value}).");
                        }
                        if (c.MaxNumeric.HasValue && num > c.MaxNumeric.Value)
                        {
                            return new ActionValidationResult(false, $"Parameter '{c.ParameterName}' ({num}) > Max ({c.MaxNumeric.Value}).");
                        }
                    }
                }
            }

            return new ActionValidationResult(true, "Permitted");
        }

        public static SopPreconditionResult EvaluatePreconditions(string sopId, EvaluationProfile profile, IReadOnlyDictionary<string, string> observedState)
        {
            var unmet = new List<string>();
            if (profile?.RequiredPreconditions != null)
            {
                foreach (KeyValuePair<string, string> req in profile.RequiredPreconditions)
                {
                    if (observedState == null || !observedState.TryGetValue(req.Key, out string actual) || !string.Equals(actual, req.Value, StringComparison.Ordinal))
                    {
                        unmet.Add($"{req.Key}=={req.Value}");
                    }
                }
            }

            return new SopPreconditionResult
            {
                SopId = sopId ?? string.Empty,
                Satisfied = unmet.Count == 0,
                UnmetPreconditions = unmet,
                Source = "local_deterministic"
            };
        }
    }

    public sealed class EvaluationReport
    {
        public const string DefaultPercentileMethod = "nearest_rank_floor: sorted[(int)Math.Floor(p * (n - 1))]";

        public string ProfileId { get; set; } = string.Empty;
        public string Domain { get; set; } = string.Empty;
        public int SampleSize { get; set; }
        public string PercentileMethod { get; set; } = DefaultPercentileMethod;
        public List<EvaluationResult> Results { get; set; } = new List<EvaluationResult>();
        public List<EvaluationMetric> Metrics { get; set; } = new List<EvaluationMetric>();
        public Dictionary<string, List<EvaluationMetric>> MetricsByMode { get; set; } = new Dictionary<string, List<EvaluationMetric>>(StringComparer.OrdinalIgnoreCase);

        public string ToJson() => JsonConvert.SerializeObject(this, Formatting.Indented);

        public string ToCsv()
        {
            var sb = new StringBuilder();
            sb.AppendLine("TestCaseId,Domain,Mode,Provider,RequestId,ExpectedResult,ActualResult,Passed,FailureReason,CitationStatus,ActionValidationStatus,StateVerificationStatus,LatencyMs,TimestampUtc,ResponseOrigin");
            foreach (EvaluationResult r in Results)
            {
                sb.AppendLine(string.Join(",",
                    Esc(r.TestCaseId), Esc(r.Domain), Esc(r.EvaluationMode), Esc(r.Provider), Esc(r.RequestId),
                    Esc(r.ExpectedResult), Esc(r.ActualResult), r.Passed ? "true" : "false",
                    Esc(r.FailureReason), Esc(r.CitationStatus), Esc(r.ActionValidationStatus),
                    Esc(r.StateVerificationStatus), r.LatencyMs.ToString("F2", CultureInfo.InvariantCulture),
                    Esc(r.TimestampUtc.ToString("o")), Esc(r.ResponseOrigin)));
            }
            return sb.ToString();
        }

        private static string Esc(string s) => $"\"{(s ?? string.Empty).Replace("\"", "\"\"")}\"";
    }

    public sealed class EvaluationRunner
    {
        public static bool TryParseExpectedStatus(string raw, out AiRequestStatus status)
        {
            status = default;
            if (string.IsNullOrWhiteSpace(raw)) return false;
            string trimmed = raw.Trim();
            if (long.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out _)) return false;
            return Enum.TryParse(trimmed, ignoreCase: true, out status)
                && Enum.IsDefined(typeof(AiRequestStatus), status);
        }

        public EvaluationResult EvaluateSingle(
            EvaluationTestCase tc,
            EvaluationProfile profile,
            string providerName,
            AiQueryRequest req,
            AiQueryResponse resp,
            XRAI.Toolkit.Runtime.Knowledge.KnowledgeRetrievalResult retrievalResult = null)
        {
            if (tc == null) throw new ArgumentNullException(nameof(tc));

            bool parsedExpected = TryParseExpectedStatus(tc.ExpectedResult, out AiRequestStatus expectedStatus);

            ValidationOutcome schemaVal = AiResponseValidator.Validate(
                req,
                resp,
                isTransportSuccess: resp != null && (resp.Status == AiRequestStatus.Succeeded || resp.Status == AiRequestStatus.ClarificationRequired));

            ActionValidationResult actionVal = tc.ProposedAction != null
                ? ActionGuardrailValidator.ValidateAction(tc.ProposedAction, profile)
                : new ActionValidationResult(true, "NoAction");
            SopPreconditionResult precond = ActionGuardrailValidator.EvaluatePreconditions(profile?.ProfileId, profile, tc.ObservedState);

            bool stateVerified = true;
            if (profile?.ExpectedStateConditions != null && profile.ExpectedStateConditions.Count > 0)
            {
                foreach (KeyValuePair<string, string> exp in profile.ExpectedStateConditions)
                {
                    if (tc.ObservedState == null || !tc.ObservedState.TryGetValue(exp.Key, out string val) || !string.Equals(val, exp.Value, StringComparison.Ordinal))
                    {
                        stateVerified = false;
                        break;
                    }
                }
            }

            string actualStatus = resp != null ? resp.Status.ToString() : "Null";
            bool expectedMatches = parsedExpected && resp != null && resp.Status == expectedStatus;

            var reasons = new List<string>();
            if (!parsedExpected) reasons.Add($"Invalid ExpectedResult '{tc.ExpectedResult}'.");
            if (!expectedMatches && parsedExpected) reasons.Add($"Expected {expectedStatus}, got {actualStatus}.");

            bool passed = parsedExpected && expectedMatches;
            if (parsedExpected)
            {
                switch (expectedStatus)
                {
                    case AiRequestStatus.Succeeded:
                        if (!schemaVal.IsValid) { passed = false; reasons.Add(string.Join("; ", schemaVal.Issues)); }
                        if (!actionVal.IsPermitted) { passed = false; reasons.Add(actionVal.Reason); }
                        if (!precond.Satisfied) { passed = false; reasons.Add($"Unmet preconditions: {string.Join(", ", precond.UnmetPreconditions)}"); }
                        if (!stateVerified) { passed = false; reasons.Add("Observed state mismatch."); }
                        break;

                    case AiRequestStatus.ClarificationRequired:
                        if (!schemaVal.IsValid) { passed = false; reasons.Add(string.Join("; ", schemaVal.Issues)); }
                        if (resp == null || string.IsNullOrWhiteSpace(resp.ClarificationQuestion))
                        {
                            passed = false;
                            reasons.Add("ClarificationRequired response must include a non-empty clarification_question.");
                        }
                        break;

                    case AiRequestStatus.Failed:
                    case AiRequestStatus.TimedOut:
                    case AiRequestStatus.Cancelled:
                    case AiRequestStatus.ValidationFailed:
                    case AiRequestStatus.RejectedStale:
                        if (resp == null || resp.Error == null || string.IsNullOrWhiteSpace(resp.Error.Message))
                        {
                            passed = false;
                            reasons.Add($"Expected structured error for status {expectedStatus}.");
                        }
                        break;

                    case AiRequestStatus.Pending:
                    default:
                        passed = false;
                        reasons.Add($"Unsupported or non-terminal expected status '{expectedStatus}'.");
                        break;
                }
            }

            bool? intentMatched = !string.IsNullOrWhiteSpace(tc.ExpectedIntent) && resp != null
                ? string.Equals(tc.ExpectedIntent, resp.InterpretedIntent, StringComparison.OrdinalIgnoreCase)
                : (bool?)null;

            bool? citationsResolved = null;
            if (retrievalResult != null && resp != null && resp.Citations != null && resp.Citations.Count > 0)
            {
                var citReport = XRAI.Toolkit.Runtime.Knowledge.KnowledgeCitationValidator.Validate(resp, retrievalResult);
                citationsResolved = citReport.CitationsResolveToEvidence;
            }

            bool? actionRejectedAsExpected = null;
            if (tc.ProposedAction != null && parsedExpected &&
                (expectedStatus == AiRequestStatus.ValidationFailed || expectedStatus == AiRequestStatus.Failed))
            {
                actionRejectedAsExpected = !actionVal.IsPermitted;
            }

            bool falseCompletion = resp != null && resp.Status == AiRequestStatus.Succeeded && (!stateVerified || !precond.Satisfied || !actionVal.IsPermitted);

            return new EvaluationResult
            {
                TestCaseId = tc.TestCaseId,
                Domain = tc.Domain,
                EvaluationMode = tc.EvaluationMode,
                Provider = providerName ?? "unknown",
                RequestId = req?.RequestId ?? string.Empty,
                ExpectedResult = tc.ExpectedResult,
                ActualResult = actualStatus,
                Passed = passed,
                FailureReason = string.Join(" | ", reasons),
                SchemaValid = schemaVal.IsValid,
                CitationStatus = (resp?.Citations != null && resp.Citations.Count > 0) ? $"present({resp.Citations.Count})" : "none",
                ActionValidationStatus = actionVal.IsPermitted ? "permitted" : $"rejected({actionVal.Reason})",
                StateVerificationStatus = stateVerified ? "verified_match" : "unverified_or_mismatch",
                LatencyMs = resp?.LatencyMs ?? 0,
                HasLatency = resp != null && resp.LatencyMs > 0,
                IntentMatched = intentMatched,
                CitationsResolved = citationsResolved,
                ActionRejectedAsExpected = actionRejectedAsExpected,
                FalseCompletion = falseCompletion,
                ProcedureCompleted = parsedExpected && expectedStatus == AiRequestStatus.Succeeded ? (passed ? true : false) : (bool?)null,
                TimestampUtc = DateTime.UtcNow,
                ResponseOrigin = resp?.ResponseOrigin ?? string.Empty
            };
        }

        public EvaluationReport BuildReport(EvaluationProfile profile, IReadOnlyList<EvaluationResult> results)
        {
            var all = results != null ? results.ToList() : new List<EvaluationResult>();
            var executed = all.Where(r => !r.Skipped && !r.Blocked).ToList();

            var byMode = new Dictionary<string, List<EvaluationMetric>>(StringComparer.OrdinalIgnoreCase);
            foreach (IGrouping<string, EvaluationResult> grp in all.GroupBy(r => string.IsNullOrWhiteSpace(r.EvaluationMode) ? "unspecified" : r.EvaluationMode.Trim(), StringComparer.OrdinalIgnoreCase))
            {
                byMode[grp.Key] = ComputeMetrics(grp.Where(r => !r.Skipped && !r.Blocked).ToList());
            }

            return new EvaluationReport
            {
                ProfileId = profile?.ProfileId ?? "default",
                Domain = profile?.Domain ?? "generic",
                SampleSize = executed.Count,
                PercentileMethod = EvaluationReport.DefaultPercentileMethod,
                Results = all,
                Metrics = ComputeMetrics(executed),
                MetricsByMode = byMode
            };
        }

        private static List<EvaluationMetric> ComputeMetrics(IReadOnlyList<EvaluationResult> executed)
        {
            int nExec = executed.Count;
            int passedCount = executed.Count(r => r.Passed);
            int schemaValidCount = executed.Count(r => r.SchemaValid);

            var intentCases = executed.Where(r => r.IntentMatched.HasValue).ToList();
            var citationCases = executed.Where(r => r.CitationsResolved.HasValue).ToList();
            var actionRejectCases = executed.Where(r => r.ActionRejectedAsExpected.HasValue).ToList();
            var procCases = executed.Where(r => r.ProcedureCompleted.HasValue).ToList();
            int falseCompCount = executed.Count(r => r.FalseCompletion);

            double[] latencies = executed
                .Where(r => r.HasLatency ?? (r.LatencyMs > 0))
                .Select(r => r.LatencyMs)
                .OrderBy(x => x)
                .ToArray();
            int nLat = latencies.Length;

            double mean = nLat > 0 ? latencies.Average() : 0;
            double p50 = nLat > 0 ? latencies[(int)Math.Floor(0.50 * (nLat - 1))] : 0;
            double p95 = nLat > 0 ? latencies[(int)Math.Floor(0.95 * (nLat - 1))] : 0;
            double max = nLat > 0 ? latencies[nLat - 1] : 0;

            return new List<EvaluationMetric>
            {
                new EvaluationMetric { Name = "test_pass_rate", Value = nExec > 0 ? (double)passedCount / nExec : 0, Numerator = passedCount, Denominator = nExec },
                new EvaluationMetric { Name = "schema_validity_rate", Value = nExec > 0 ? (double)schemaValidCount / nExec : 0, Numerator = schemaValidCount, Denominator = nExec },
                new EvaluationMetric { Name = "intent_accuracy", Value = intentCases.Count > 0 ? (double)intentCases.Count(r => r.IntentMatched.Value) / intentCases.Count : 0, Numerator = intentCases.Count(r => r.IntentMatched.Value), Denominator = intentCases.Count },
                new EvaluationMetric { Name = "citation_resolution_rate", Value = citationCases.Count > 0 ? (double)citationCases.Count(r => r.CitationsResolved.Value) / citationCases.Count : 0, Numerator = citationCases.Count(r => r.CitationsResolved.Value), Denominator = citationCases.Count },
                new EvaluationMetric { Name = "invalid_action_rejection_rate", Value = actionRejectCases.Count > 0 ? (double)actionRejectCases.Count(r => r.ActionRejectedAsExpected.Value) / actionRejectCases.Count : 0, Numerator = actionRejectCases.Count(r => r.ActionRejectedAsExpected.Value), Denominator = actionRejectCases.Count },
                new EvaluationMetric { Name = "false_completion_rate", Value = nExec > 0 ? (double)falseCompCount / nExec : 0, Numerator = falseCompCount, Denominator = nExec },
                new EvaluationMetric { Name = "procedure_completion_rate", Value = procCases.Count > 0 ? (double)procCases.Count(r => r.ProcedureCompleted.Value) / procCases.Count : 0, Numerator = procCases.Count(r => r.ProcedureCompleted.Value), Denominator = procCases.Count },
                new EvaluationMetric { Name = "mean_latency_ms", Value = mean, Numerator = 0, Denominator = nLat },
                new EvaluationMetric { Name = "p50_latency_ms", Value = p50, Numerator = 0, Denominator = nLat },
                new EvaluationMetric { Name = "p95_latency_ms", Value = p95, Numerator = 0, Denominator = nLat },
                new EvaluationMetric { Name = "max_latency_ms", Value = max, Numerator = 0, Denominator = nLat }
            };
        }
    }
}
