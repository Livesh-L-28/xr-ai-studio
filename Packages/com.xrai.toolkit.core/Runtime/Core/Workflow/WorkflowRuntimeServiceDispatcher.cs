using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using XRAI.Toolkit.Runtime.Actions;
using XRAI.Toolkit.Runtime.Agents;
using XRAI.Toolkit.Runtime.Configuration;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Memory;
using XRAI.Toolkit.Runtime.Providers;
using XRAI.Toolkit.Runtime.Safety;
using XRAI.Toolkit.Runtime.Tools;
using XRAI.Toolkit.Runtime.Vision;
using XRAI.Toolkit.Runtime.Voice;

namespace XRAI.Toolkit.Runtime.Workflow
{
    /// <summary>
    /// Single unified runtime dispatcher connecting WorkflowRunner and RuntimeWorkflowRunner
    /// to all XR AI Studio 2.0 subsystems with session isolation, PII redaction, token tracking,
    /// and structured WorkflowTraceEntry diagnostics.
    /// </summary>
    public sealed class WorkflowRuntimeServiceDispatcher
    {
        public LlmRouterAndFallbackService LlmRouter { get; } = new LlmRouterAndFallbackService();
        public TokenUsageAndCostTracker CostTracker { get; } = new TokenUsageAndCostTracker();
        public ActionAuthorizationService AuthorizationService { get; } = new ActionAuthorizationService();
        public XraiToolRegistry ToolRegistry { get; } = new XraiToolRegistry();
        public MultiAgentOrchestrator MultiAgent { get; } = new MultiAgentOrchestrator();
        public SupervisorAgentService Supervisor { get; } = new SupervisorAgentService();
        public SemanticEpisodicMemoryStore Memory { get; } = new SemanticEpisodicMemoryStore();
        public UserProfileStore UserProfiles { get; } = new UserProfileStore();
        public SpeechInterruptionController SpeechInterruption { get; } = new SpeechInterruptionController();
        public DeploymentPolicyConfig DeploymentPolicy { get; set; } = DeploymentPolicyConfig.CreateDefault(ReleaseStageKind.Development);
        public SpatialGroundingLabelMap GroundingMap { get; } = new SpatialGroundingLabelMap();
        public bool EnablePiiRedaction { get; set; } = true;

        public async Task<LlmRoutedResponse> ExecuteLlmAsync(
            string requestId,
            AiQueryRequest request,
            CancellationToken cancellationToken = default)
        {
            var sw = Stopwatch.StartNew();
            var routed = await LlmRouter.ExecuteWithFallbackAsync(request, cancellationToken).ConfigureAwait(false);
            sw.Stop();
            CostTracker.Record(requestId, routed.SelectedProviderName, "routed", 0, 0, sw.Elapsed.TotalMilliseconds);
            return routed;
        }

        public HybridRetrievalResult ExecuteHybridRag(
            string query,
            IReadOnlyList<RankedEvidenceItem> lexical,
            IReadOnlyList<RankedEvidenceItem> semantic,
            int topK = 5)
        {
            var fused = HybridRetrievalAndRrfService.FuseReciprocalRank(lexical, semantic, rrfK: 60, topK: topK);
            if (fused.Items.Count > 0)
            {
                var reranked = QueryTransformAndRerankService.RerankByTermOverlap(query, fused.Items, topK);
                fused.Items = new List<RankedEvidenceItem>(reranked);
            }
            return fused;
        }

        public Task<MultiAgentExecutionResult> ExecuteMultiAgentAsync(
            string task,
            string sessionId,
            CancellationToken cancellationToken = default,
            int? maxStepsOverride = null,
            TimeSpan? timeBudgetOverride = null)
        {
            return MultiAgent.RunSequentialAsync(task, sessionId, cancellationToken, maxStepsOverride, timeBudgetOverride);
        }

        public Task<SupervisorDispatchResult> ExecuteSupervisorAsync(
            string agentId,
            string task,
            string sessionId,
            CancellationToken cancellationToken = default)
        {
            return Supervisor.DispatchAsync(agentId, task, sessionId, cancellationToken: cancellationToken);
        }

        public Task<XraiToolExecutionResult> ExecuteToolAsync(
            string toolId,
            string requestId,
            IReadOnlyDictionary<string, string> parameters,
            bool humanConfirmed = false,
            bool dryRun = false,
            CancellationToken cancellationToken = default)
        {
            return ToolRegistry.InvokeAsync(toolId, requestId, parameters, humanConfirmed, dryRun, cancellationToken);
        }

        public string SanitizeTrace(string raw)
        {
            return EnablePiiRedaction ? PiiRedactionService.Redact(raw ?? string.Empty) : (raw ?? string.Empty);
        }
    }
}
