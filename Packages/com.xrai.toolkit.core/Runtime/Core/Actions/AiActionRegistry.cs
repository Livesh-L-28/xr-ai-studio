using System;
using System.Collections.Generic;
using XRAI.Toolkit.Runtime.Evaluation;

namespace XRAI.Toolkit.Runtime.Actions
{
    [Serializable]
    public sealed class AiActionParameterSchema
    {
        public string Name = string.Empty;
        public string ParameterType = "string"; // string | number | boolean
        public bool Required = true;
    }

    [Serializable]
    public sealed class AiActionDefinition
    {
        public string ActionId = string.Empty;
        public string Description = string.Empty;
        public string TargetObjectId = string.Empty;
        public bool RequiresConfirmation = false;
        public List<AiActionParameterSchema> Parameters = new List<AiActionParameterSchema>();
        [NonSerialized] public Action<IReadOnlyDictionary<string, string>> Handler;
    }

    public sealed class AiActionExecutionResult
    {
        public bool Executed { get; set; }
        public bool Rejected { get; set; }
        public bool AwaitingConfirmation { get; set; }
        public string Reason { get; set; } = string.Empty;
    }

    /// <summary>
    /// Approved-action registry and safe executor.
    /// Validates parameters, permissions (EvaluationProfile), preconditions, and confirmation.
    /// Never executes arbitrary AI-generated C# code, shell commands, or unrestricted reflection.
    /// </summary>
    public sealed class AiActionRegistry
    {
        private readonly object _execLock = new object();
        private readonly Dictionary<string, AiActionDefinition> _actions = new Dictionary<string, AiActionDefinition>(StringComparer.Ordinal);
        private readonly HashSet<string> _executedRequestActions = new HashSet<string>(StringComparer.Ordinal);

        public void Register(AiActionDefinition def)
        {
            if (def == null || string.IsNullOrWhiteSpace(def.ActionId)) throw new ArgumentException("ActionId is required.");
            lock (_execLock) { _actions[def.ActionId] = def; }
        }

        public bool Unregister(string actionId)
        {
            lock (_execLock) { return !string.IsNullOrWhiteSpace(actionId) && _actions.Remove(actionId); }
        }

        public IReadOnlyCollection<AiActionDefinition> All { get { lock (_execLock) { return new List<AiActionDefinition>(_actions.Values); } } }
        public bool TryGet(string actionId, out AiActionDefinition def) { lock (_execLock) { return _actions.TryGetValue(actionId ?? string.Empty, out def); } }

        public AiActionExecutionResult ExecuteOnceForRequest(
            string requestId,
            ProposedAction proposed,
            EvaluationProfile profile,
            IReadOnlyDictionary<string, string> observedState = null,
            bool userConfirmed = false)
        {
            if (!string.IsNullOrWhiteSpace(requestId) && proposed != null && !string.IsNullOrWhiteSpace(proposed.ActionId))
            {
                string key = $"{requestId}::{proposed.ActionId}";
                lock (_execLock)
                {
                    if (_executedRequestActions.Contains(key))
                    {
                        return new AiActionExecutionResult { Rejected = true, Reason = $"Duplicate action '{proposed.ActionId}' rejected for request '{requestId}'." };
                    }
                    AiActionExecutionResult res = Execute(proposed, profile, observedState, userConfirmed);
                    if (res.Executed) _executedRequestActions.Add(key);
                    return res;
                }
            }
            return Execute(proposed, profile, observedState, userConfirmed);
        }

        public AiActionExecutionResult Execute(
            ProposedAction proposed,
            EvaluationProfile profile,
            IReadOnlyDictionary<string, string> observedState = null,
            bool userConfirmed = false)
        {
            if (proposed == null || string.IsNullOrWhiteSpace(proposed.ActionId))
            {
                return new AiActionExecutionResult { Rejected = true, Reason = "ProposedAction is null or missing ActionId." };
            }

            if (!_actions.TryGetValue(proposed.ActionId, out AiActionDefinition def))
            {
                return new AiActionExecutionResult { Rejected = true, Reason = $"Action '{proposed.ActionId}' is not registered." };
            }

            if (!string.IsNullOrWhiteSpace(def.TargetObjectId) &&
                !string.Equals(def.TargetObjectId, proposed.TargetObjectId, StringComparison.Ordinal))
            {
                return new AiActionExecutionResult { Rejected = true, Reason = $"Target mismatch: expected '{def.TargetObjectId}', got '{proposed.TargetObjectId}'." };
            }

            if (def.Parameters != null)
            {
                foreach (AiActionParameterSchema p in def.Parameters)
                {
                    if (p == null || string.IsNullOrWhiteSpace(p.Name)) continue;
                    string rawVal = null;
                    bool hasVal = proposed.Parameters != null && proposed.Parameters.TryGetValue(p.Name, out rawVal) && !string.IsNullOrWhiteSpace(rawVal);
                    if (p.Required && !hasVal)
                    {
                        return new AiActionExecutionResult { Rejected = true, Reason = $"Missing required parameter '{p.Name}'." };
                    }
                    if (hasVal && string.Equals(p.ParameterType, "number", StringComparison.OrdinalIgnoreCase) &&
                        !double.TryParse(rawVal, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _))
                    {
                        return new AiActionExecutionResult { Rejected = true, Reason = $"Parameter '{p.Name}' must be numeric." };
                    }
                    if (hasVal && string.Equals(p.ParameterType, "boolean", StringComparison.OrdinalIgnoreCase) &&
                        !bool.TryParse(rawVal, out _))
                    {
                        return new AiActionExecutionResult { Rejected = true, Reason = $"Parameter '{p.Name}' must be boolean." };
                    }
                }
            }

            if (profile != null)
            {
                ActionValidationResult guardrail = ActionGuardrailValidator.ValidateAction(proposed, profile);
                if (!guardrail.IsPermitted)
                {
                    return new AiActionExecutionResult { Rejected = true, Reason = guardrail.Reason };
                }

                SopPreconditionResult precond = ActionGuardrailValidator.EvaluatePreconditions(profile.ProfileId, profile, observedState);
                if (!precond.Satisfied)
                {
                    return new AiActionExecutionResult { Rejected = true, Reason = $"Unmet preconditions: {string.Join(", ", precond.UnmetPreconditions)}" };
                }
            }

            if (def.RequiresConfirmation && !userConfirmed)
            {
                return new AiActionExecutionResult { AwaitingConfirmation = true, Reason = $"Action '{def.ActionId}' requires explicit confirmation." };
            }

            def.Handler?.Invoke(proposed.Parameters ?? new Dictionary<string, string>());
            return new AiActionExecutionResult { Executed = true, Reason = "Executed approved action." };
        }

        /// <summary>
        /// Executes an action with strict single-use, expiring, request-bound, and parameter-bound
        /// approval token verification via ActionAuthorizationService.
        /// Prevents replay, expiry, parameter tampering, and confirmation bypass.
        /// </summary>
        public AiActionExecutionResult ExecuteAuthorized(
            string requestId,
            ProposedAction proposed,
            EvaluationProfile profile,
            ActionAuthorizationService authorizationService,
            string approvalTokenId,
            IReadOnlyDictionary<string, string> observedState = null)
        {
            if (proposed == null || string.IsNullOrWhiteSpace(proposed.ActionId))
                return new AiActionExecutionResult { Rejected = true, Reason = "ProposedAction is null or missing ActionId." };

            lock (_execLock)
            {
                if (!_actions.TryGetValue(proposed.ActionId, out AiActionDefinition def))
                    return new AiActionExecutionResult { Rejected = true, Reason = $"Action '{proposed.ActionId}' is not registered." };

                string key = string.IsNullOrWhiteSpace(requestId) ? null : $"{requestId}::{proposed.ActionId}";
                if (key != null && _executedRequestActions.Contains(key))
                    return new AiActionExecutionResult { Rejected = true, Reason = $"Duplicate action '{proposed.ActionId}' rejected for request '{requestId}'." };

                if (def.RequiresConfirmation)
                {
                    if (authorizationService == null)
                        return new AiActionExecutionResult { Rejected = true, Reason = "ActionAuthorizationService is required for confirmation-gated actions." };

                    ActionAuthorizationResult auth = authorizationService.ConsumeAndValidate(
                        approvalTokenId,
                        requestId,
                        proposed.ActionId,
                        proposed.TargetObjectId,
                        proposed.Parameters);

                    if (!auth.Authorized)
                        return new AiActionExecutionResult { Rejected = true, Reason = $"[{auth.Code}] {auth.Reason}" };
                }

                AiActionExecutionResult result = Execute(proposed, profile, observedState, userConfirmed: true);
                if (result.Executed && key != null)
                    _executedRequestActions.Add(key);
                return result;
            }
        }
    }
}
