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

    /// <summary>Sequential execution with bounded steps and a deadline for the entire run.
    /// A provider must cooperate with cancellation to stop its own outstanding work; late
    /// results are ignored and faults observed when execution returns at the deadline.</summary>
    public sealed class MultiAgentOrchestrator
    {
        private readonly List<AgentRoleSpec> _agents = new List<AgentRoleSpec>();
        private readonly object _agentsLock = new object();

        public int MaxSteps { get; set; } = 6;
        public TimeSpan TimeBudget { get; set; } = TimeSpan.FromSeconds(60);

        public void RegisterAgent(AgentRoleSpec spec)
        {
            if (spec == null || string.IsNullOrWhiteSpace(spec.AgentId) || spec.Provider == null)
                throw new ArgumentException("AgentId and Provider are required.");
            lock (_agentsLock) _agents.Add(spec);
        }

        public async Task<MultiAgentExecutionResult> RunSequentialAsync(
            string initialTask,
            string sessionId,
            CancellationToken cancellationToken = default,
            int? maxStepsOverride = null,
            TimeSpan? timeBudgetOverride = null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var result = new MultiAgentExecutionResult();
            AgentRoleSpec[] agents;
            lock (_agentsLock) agents = _agents.ToArray();
            if (agents.Length == 0)
            {
                result.FailureReason = "No agents are registered in the orchestrator.";
                return result;
            }
            int maxSteps = maxStepsOverride ?? MaxSteps;
            TimeSpan budget = timeBudgetOverride ?? TimeBudget;
            // CancelAfter uses a 32-bit millisecond interval on supported Unity runtimes.
            if (maxSteps <= 0 || budget <= TimeSpan.Zero || budget.TotalMilliseconds > int.MaxValue)
            {
                result.BudgetExceeded = true;
                result.FailureReason = "MaxSteps and TimeBudget must be positive; TimeBudget must not exceed Int32.MaxValue milliseconds.";
                return result;
            }

            var totalWatch = Stopwatch.StartNew();
            string currentInput = initialTask ?? string.Empty;
            using (var runCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                runCts.CancelAfter(budget);
                Task cancelled = Task.Delay(Timeout.Infinite, runCts.Token);
                try
                {
                for (int i = 0; i < agents.Length; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (i >= maxSteps)
                    {
                        result.BudgetExceeded = true;
                        result.FailureReason = $"Step budget ({maxSteps}) exhausted with {agents.Length - i} agent(s) unfinished.";
                        return result;
                    }
                    if (runCts.IsCancellationRequested || totalWatch.Elapsed >= budget)
                    {
                        result.BudgetExceeded = true;
                        result.FailureReason = $"Time budget ({budget.TotalSeconds:F1}s) exceeded before step {i + 1}.";
                        return result;
                    }
                    var agent = agents[i];
                    var stepWatch = Stopwatch.StartNew();
                    var trace = new AgentTraceStep { AgentId = agent.AgentId, Role = agent.Role, Input = currentInput };
                    var req = new AiQueryRequest
                    {
                        SessionId = sessionId,
                        Question = $"{agent.SystemInstruction}\n\nTask Input:\n{currentInput}"
                    };
                    Task<AiQueryResponse> pending = null;
                    try
                    {
                        pending = agent.Provider.QueryAsync(req, runCts.Token);
                        if (pending == null) throw new InvalidOperationException("Agent provider returned a null task.");
                        await Task.WhenAny(pending, cancelled).ConfigureAwait(false);
                        cancellationToken.ThrowIfCancellationRequested();
                        if (runCts.IsCancellationRequested || totalWatch.Elapsed >= budget)
                        {
                            ObserveFault(pending);
                            result.BudgetExceeded = true;
                            result.FailureReason = $"Time budget ({budget.TotalSeconds:F1}s) exceeded during agent '{agent.AgentId}'.";
                            trace.ErrorMessage = result.FailureReason;
                            return result;
                        }
                        AiQueryResponse response = await pending.ConfigureAwait(false);
                        cancellationToken.ThrowIfCancellationRequested();
                        trace.Succeeded = response != null && response.Status == AiRequestStatus.Succeeded;
                        trace.Output = response?.Answer ?? string.Empty;
                        trace.ErrorMessage = trace.Succeeded ? string.Empty : (response?.Error?.Message ?? "Agent returned non-success status.");
                        if (!trace.Succeeded)
                        {
                            result.FailureReason = $"Agent '{agent.AgentId}' failed.";
                            return result;
                        }
                        currentInput = trace.Output;
                    }
                    catch (OperationCanceledException)
                    {
                        ObserveFault(pending);
                        cancellationToken.ThrowIfCancellationRequested();
                        if (!runCts.IsCancellationRequested) throw;
                        result.BudgetExceeded = true;
                        result.FailureReason = $"Time budget ({budget.TotalSeconds:F1}s) exceeded during agent '{agent.AgentId}'.";
                        trace.ErrorMessage = result.FailureReason;
                        return result;
                    }
                    catch (Exception ex)
                    {
                        trace.ErrorMessage = ex.Message;
                        result.FailureReason = $"Agent '{agent.AgentId}' threw exception: {ex.Message}";
                        return result;
                    }
                    finally
                    {
                        stepWatch.Stop();
                        trace.LatencyMs = stepWatch.Elapsed.TotalMilliseconds;
                        result.Trace.Add(trace);
                    }
                }
                }
                finally
                {
                    // Release the cancellation waiter on every completion path.
                    runCts.Cancel();
                }
            }
            result.Succeeded = true;
            result.FinalOutput = currentInput;
            return result;
        }

        private static void ObserveFault(Task task)
        {
            if (task == null) return;
            task.ContinueWith(completed => { var observed = completed.Exception; },
                CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }
    }
}
