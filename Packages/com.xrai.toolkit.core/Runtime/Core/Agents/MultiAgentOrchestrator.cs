using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using XRAI.Toolkit.Runtime.Contracts;

namespace XRAI.Toolkit.Runtime.Agents
{
    public sealed class AgentRoleSpec
    {
        public string AgentId = string.Empty;
        public string Role = string.Empty;
        public string SystemInstruction = string.Empty;
        public IAiAssistantProvider Provider;
    }

    public sealed class AgentTraceStep
    {
        public string AgentId = string.Empty;
        public string Role = string.Empty;
        public string Input = string.Empty;
        public string Output = string.Empty;
        public bool Succeeded;
        public double LatencyMs;
        public string ErrorMessage = string.Empty;
    }

    public sealed class MultiAgentExecutionResult
    {
        public bool Succeeded;
        public bool BudgetExceeded;
        public string FinalOutput = string.Empty;
        public string FailureReason = string.Empty;
        public List<AgentTraceStep> Trace = new List<AgentTraceStep>();
    }

    /// <summary>
    /// Bounded sequential multi-agent orchestrator with strict max-step count,
    /// wall-clock time budget, cancellation support, and full execution trace.
    /// Prevents infinite delegation loops.
    /// </summary>
    public sealed class MultiAgentOrchestrator
    {
        private readonly List<AgentRoleSpec> _agents = new List<AgentRoleSpec>();

        public int MaxSteps { get; set; } = 6;
        public TimeSpan TimeBudget { get; set; } = TimeSpan.FromSeconds(60);

        public void RegisterAgent(AgentRoleSpec spec)
        {
            if (spec == null || string.IsNullOrWhiteSpace(spec.AgentId) || spec.Provider == null)
                throw new ArgumentException("AgentId and Provider are required.");
            _agents.Add(spec);
        }

        public async Task<MultiAgentExecutionResult> RunSequentialAsync(
            string initialTask,
            string sessionId,
            CancellationToken cancellationToken = default)
        {
            var result = new MultiAgentExecutionResult();
            if (_agents.Count == 0)
            {
                result.FailureReason = "No agents are registered in the orchestrator.";
                return result;
            }

            var totalWatch = Stopwatch.StartNew();
            string currentInput = initialTask ?? string.Empty;
            int stepsToRun = Math.Min(_agents.Count, Math.Max(1, MaxSteps));

            for (int i = 0; i < stepsToRun; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (totalWatch.Elapsed > TimeBudget)
                {
                    result.BudgetExceeded = true;
                    result.FailureReason = $"Time budget ({TimeBudget.TotalSeconds:F1}s) exceeded before step {i + 1}.";
                    return result;
                }

                var agent = _agents[i];
                var stepWatch = Stopwatch.StartNew();
                var req = new AiQueryRequest
                {
                    SessionId = sessionId,
                    Question = $"{agent.SystemInstruction}\n\nTask Input:\n{currentInput}"
                };

                try
                {
                    AiQueryResponse res = await agent.Provider.QueryAsync(req, cancellationToken);
                    stepWatch.Stop();
                    bool ok = res != null && res.Status == AiRequestStatus.Succeeded;

                    result.Trace.Add(new AgentTraceStep
                    {
                        AgentId = agent.AgentId,
                        Role = agent.Role,
                        Input = currentInput,
                        Output = res?.Answer ?? string.Empty,
                        Succeeded = ok,
                        LatencyMs = stepWatch.Elapsed.TotalMilliseconds,
                        ErrorMessage = ok ? string.Empty : (res?.Error?.Message ?? "Agent returned non-success status.")
                    });

                    if (!ok)
                    {
                        result.FailureReason = $"Agent '{agent.AgentId}' failed.";
                        return result;
                    }

                    currentInput = res.Answer ?? string.Empty;
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    stepWatch.Stop();
                    result.Trace.Add(new AgentTraceStep
                    {
                        AgentId = agent.AgentId,
                        Role = agent.Role,
                        Input = currentInput,
                        Succeeded = false,
                        LatencyMs = stepWatch.Elapsed.TotalMilliseconds,
                        ErrorMessage = ex.Message
                    });
                    result.FailureReason = $"Agent '{agent.AgentId}' threw exception: {ex.Message}";
                    return result;
                }
            }

            result.Succeeded = true;
            result.FinalOutput = currentInput;
            return result;
        }
    }
}
