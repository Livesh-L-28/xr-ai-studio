using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using XRAI.Toolkit.Runtime.Actions;
using XRAI.Toolkit.Runtime.Evaluation;

namespace XRAI.Toolkit.Runtime.Validation
{
    public sealed class StructuredAiPayload
    {
        public string Answer = string.Empty;
        public string Status = "Succeeded";
        public string ClarificationQuestion = string.Empty;
        public string TargetObjectId = string.Empty;
        public string RequestedAction = string.Empty;
        public Dictionary<string, string> Parameters = new Dictionary<string, string>(StringComparer.Ordinal);
        public List<string> Citations = new List<string>();
    }

    public sealed class StructuredValidationResult
    {
        public bool IsValid;
        public string ErrorMessage = string.Empty;
        public StructuredAiPayload Payload;
    }

    /// <summary>
    /// Validates structured JSON AI responses against registered targets and actions.
    /// Rejects malformed JSON, unknown targets, and unregistered actions.
    /// </summary>
    public static class StructuredResponseValidator
    {
        public static StructuredValidationResult Validate(
            string rawJson,
            AiActionRegistry actionRegistry = null,
            EvaluationProfile profile = null)
        {
            if (string.IsNullOrWhiteSpace(rawJson))
            {
                return new StructuredValidationResult { IsValid = false, ErrorMessage = "Structured response is empty." };
            }

            JObject obj;
            try
            {
                obj = JObject.Parse(rawJson.Trim());
            }
            catch (JsonException ex)
            {
                return new StructuredValidationResult { IsValid = false, ErrorMessage = $"Malformed structured JSON: {ex.Message}" };
            }

            var payload = new StructuredAiPayload
            {
                Answer = obj["answer"]?.ToString() ?? string.Empty,
                Status = obj["status"]?.ToString() ?? "Succeeded",
                ClarificationQuestion = obj["clarification_question"]?.ToString() ?? string.Empty,
                TargetObjectId = obj["target_object_id"]?.ToString() ?? string.Empty,
                RequestedAction = obj["requested_action"]?.ToString() ?? string.Empty
            };

            if (obj["citations"] is JArray cits)
            {
                foreach (JToken c in cits)
                {
                    string s = c?.ToString();
                    if (!string.IsNullOrWhiteSpace(s)) payload.Citations.Add(s);
                }
            }

            if (obj["parameters"] is JObject parms)
            {
                foreach (JProperty prop in parms.Properties())
                {
                    payload.Parameters[prop.Name] = prop.Value?.ToString() ?? string.Empty;
                }
            }

            if (string.IsNullOrWhiteSpace(payload.Answer) && string.IsNullOrWhiteSpace(payload.ClarificationQuestion))
            {
                return new StructuredValidationResult { IsValid = false, ErrorMessage = "Structured response requires 'answer' or 'clarification_question'." };
            }

            if (!string.IsNullOrWhiteSpace(payload.RequestedAction))
            {
                if (actionRegistry != null && !actionRegistry.TryGet(payload.RequestedAction, out _))
                {
                    return new StructuredValidationResult
                    {
                        IsValid = false,
                        ErrorMessage = $"Action '{payload.RequestedAction}' is not registered in AiActionRegistry."
                    };
                }
                if (profile != null)
                {
                    ActionValidationResult guardrail = ActionGuardrailValidator.ValidateAction(new ProposedAction
                    {
                        ActionId = payload.RequestedAction,
                        TargetObjectId = payload.TargetObjectId,
                        Parameters = payload.Parameters
                    }, profile);
                    if (!guardrail.IsPermitted)
                    {
                        return new StructuredValidationResult { IsValid = false, ErrorMessage = guardrail.Reason };
                    }
                }
            }

            return new StructuredValidationResult { IsValid = true, Payload = payload };
        }
    }
}
