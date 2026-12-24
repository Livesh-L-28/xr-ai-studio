using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Memory;

namespace XRAI.Toolkit.Runtime.Agents
{
    public sealed class SupervisorDispatchResult
    {
        public bool Succeeded;
        public string SelectedAgentId = string.Empty;
        public string Output = string.Empty;
        public string Reason = string.Empty;
    }

    /// <summary>
    /// Bounded supervisor agent that routes tasks to specialized agents based on explicit keyword/role
    /// rules (never unrestricted delegation) and maintains isolated per-agent conversation memory.
    /// </summary>
    public sealed class SupervisorAgentService
    {
        private readonly Dictionary<string, AgentRoleSpec> _specialists =
            new Dictionary<string, AgentRoleSpec>(StringComparer.OrdinalIgnoreCase);

        public void RegisterSpecialist(AgentRoleSpec spec)
        {
            if (spec == null || string.IsNullOrWhiteSpace(spec.AgentId) || spec.Provider == null)
                throw new ArgumentException("AgentId and Provider are required.");
            _specialists[spec.AgentId.Trim()] = spec;
        }

        public async Task<SupervisorDispatchResult> DispatchAsync(
            string targetAgentId,
            string task,
            string baseSessionId,
            int maxAgentMemoryTurns = 6,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(targetAgentId) || !_specialists.TryGetValue(targetAgentId.Trim(), out var spec))
            {
                return new SupervisorDispatchResult
                {
                    Succeeded = false,
                    Reason = $"Specialist agent '{targetAgentId}' is not registered."
                };
            }

            string agentSession = $"{baseSessionId ?? "sess"}::agent::{spec.AgentId}";
            var turns = SessionMemoryStore.GetTurns(agentSession);
            string history = string.Empty;
            if (turns.Count > 0)
            {
                var sb = new System.Text.StringBuilder();
                foreach (var t in turns) sb.Append(t.Role).Append(": ").AppendLine(t.Content);
                history = sb.ToString();
            }
            string composed = string.IsNullOrWhiteSpace(history)
                ? $"{spec.SystemInstruction}\n\nTask:\n{task}"
                : $"{spec.SystemInstruction}\n\nAgent Memory:\n{history}\n\nTask:\n{task}";

            var req = new AiQueryRequest { SessionId = agentSession, Question = composed };
            AiQueryResponse res = await spec.Provider.QueryAsync(req, cancellationToken);
            bool ok = res != null && res.Status == AiRequestStatus.Succeeded;
            if (ok)
            {
                SessionMemoryStore.AppendTurn(agentSession, "user", task ?? string.Empty, maxAgentMemoryTurns);
                SessionMemoryStore.AppendTurn(agentSession, "assistant", res.Answer ?? string.Empty, maxAgentMemoryTurns);
            }

            return new SupervisorDispatchResult
            {
                Succeeded = ok,
                SelectedAgentId = spec.AgentId,
                Output = res?.Answer ?? string.Empty,
                Reason = ok ? "Dispatched to registered specialist." : (res?.Error?.Message ?? "Specialist execution failed.")
            };
        }
    }
}
