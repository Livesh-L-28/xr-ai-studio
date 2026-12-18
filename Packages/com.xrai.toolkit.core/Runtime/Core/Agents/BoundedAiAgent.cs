using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using XRAI.Toolkit.Runtime.Actions;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Evaluation;

namespace XRAI.Toolkit.Runtime.Agents
{
    [Serializable]
    public sealed class BoundedAgentOptions
    {
        public int MaxIterations = 4;
        public float TimeBudgetSeconds = 30f;
        public bool RequireToolApproval = true;
    }

    public sealed class AgentStepTrace
    {
        public int Iteration { get; set; }
        public string ModelAnswer { get; set; } = string.Empty;
        public ProposedAction ProposedAction { get; set; }
        public AiActionExecutionResult ActionResult { get; set; }
    }

    public sealed class BoundedAgentResult
    {
        public bool Completed { get; set; }
        public bool Cancelled { get; set; }
        public bool BudgetExhausted { get; set; }
        public string FinalAnswer { get; set; } = string.Empty;
        public List<AgentStepTrace> Trace { get; } = new List<AgentStepTrace>();
    }

    /// <summary>
    /// Controlled multi-step agent loop with strict iteration caps, time budgets,
    /// cancellation, execution traces, and AiActionRegistry gating.
    /// </summary>
    public sealed class BoundedAiAgent
    {
        private readonly IAiAssistantProvider _provider;
        private readonly AiActionRegistry _actions;
        private readonly EvaluationProfile _profile;

        public BoundedAiAgent(IAiAssistantProvider provider, AiActionRegistry actions, EvaluationProfile profile = null)
        {
            _provider = provider ?? throw new ArgumentNullException(nameof(provider));
            _actions = actions ?? throw new ArgumentNullException(nameof(actions));
            _profile = profile;
        }

        public async Task<BoundedAgentResult> RunAsync(
            string goalQuestion,
            string sessionId,
            BoundedAgentOptions options = null,
            Func<IReadOnlyDictionary<string, string>> observedStateProvider = null,
            Func<ProposedAction, bool> approvalCallback = null,
            CancellationToken cancellationToken = default)
        {
            BoundedAgentOptions opts = options ?? new BoundedAgentOptions();
            int maxIter = Math.Max(1, opts.MaxIterations);
            var sw = Stopwatch.StartNew();
            var result = new BoundedAgentResult();
            string currentPrompt = goalQuestion ?? string.Empty;

            for (int i = 1; i <= maxIter; i++)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    result.Cancelled = true;
                    return result;
                }
                if (sw.Elapsed.TotalSeconds >= opts.TimeBudgetSeconds)
                {
                    result.BudgetExhausted = true;
                    return result;
                }

                AiQueryResponse resp = await _provider.QueryAsync(new AiQueryRequest
                {
                    SessionId = sessionId,
                    Question = currentPrompt
                }, cancellationToken).ConfigureAwait(false);

                if (resp == null || resp.Status != AiRequestStatus.Succeeded)
                {
                    result.FinalAnswer = resp?.Error?.Message ?? "Agent query failed.";
                    return result;
                }

                var trace = new AgentStepTrace { Iteration = i, ModelAnswer = resp.Answer };
                ProposedAction proposed = TryExtractProposedAction(resp);
                trace.ProposedAction = proposed;

                if (proposed == null)
                {
                    result.Trace.Add(trace);
                    result.Completed = true;
                    result.FinalAnswer = resp.Answer;
                    return result;
                }

                bool approved = !opts.RequireToolApproval || (approvalCallback != null && approvalCallback(proposed));
                if (!approved)
                {
                    trace.ActionResult = new AiActionExecutionResult { Rejected = true, Reason = "Tool execution denied by approval policy." };
                    result.Trace.Add(trace);
                    result.FinalAnswer = trace.ActionResult.Reason;
                    return result;
                }

                IReadOnlyDictionary<string, string> obs = observedStateProvider?.Invoke();
                AiActionExecutionResult execRes = _actions.Execute(proposed, _profile, obs, userConfirmed: approved);
                trace.ActionResult = execRes;
                result.Trace.Add(trace);

                if (execRes.Rejected)
                {
                    result.FinalAnswer = execRes.Reason;
                    return result;
                }

                currentPrompt = $"Tool '{proposed.ActionId}' executed ({execRes.Reason}). Provide final answer or next step for: {goalQuestion}";
            }

            result.BudgetExhausted = true;
            result.FinalAnswer = $"Reached MaxIterations ({maxIter}).";
            return result;
        }

        private static ProposedAction TryExtractProposedAction(AiQueryResponse resp)
        {
            if (resp.GuidanceActions != null && resp.GuidanceActions.Count > 0)
            {
                AiGuidanceAction ga = resp.GuidanceActions[0];
                if (!string.IsNullOrWhiteSpace(ga?.ActionType))
                {
                    return new ProposedAction { ActionId = ga.ActionType, TargetObjectId = ga.TargetObjectId ?? string.Empty };
                }
            }
            if (!string.IsNullOrWhiteSpace(resp.Answer) && resp.Answer.TrimStart().StartsWith("{", StringComparison.Ordinal))
            {
                try
                {
                    ProposedAction parsed = JsonConvert.DeserializeObject<ProposedAction>(resp.Answer);
                    if (parsed != null && !string.IsNullOrWhiteSpace(parsed.ActionId)) return parsed;
                }
                catch { /* not a tool call JSON */ }
            }
            return null;
        }
    }
}
