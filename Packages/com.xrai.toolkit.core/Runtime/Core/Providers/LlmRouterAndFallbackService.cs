using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using XRAI.Toolkit.Runtime.Contracts;

namespace XRAI.Toolkit.Runtime.Providers
{
    public sealed class LlmRouteAttempt
    {
        public string ProviderName = string.Empty;
        public bool Succeeded;
        public double LatencyMs;
        public string ErrorMessage = string.Empty;
    }

    public enum LlmRoutingObjective
    {
        Balanced,
        HighestQuality,
        LowestLatency,
        LowestCost
    }

    /// <summary>Declared provider characteristics used for explicit constrained routing.</summary>
    [Serializable]
    public sealed class LlmProviderRouteProfile
    {
        public double QualityScore = 3.0;
        public double ExpectedLatencyMs = 1000.0;
        public double CostPer1KTokens;
        public bool SupportsVision;
        public bool SupportsToolCalling;
        public List<string> TaskTypes = new List<string>();
    }

    public sealed class LlmRoutedResponse
    {
        public AiQueryResponse Response;
        public string SelectedProviderName = string.Empty;
        public bool UsedFallback;
        public List<LlmRouteAttempt> Attempts = new List<LlmRouteAttempt>();
    }

    /// <summary>
    /// Selects eligible providers by request objective, then uses the remaining ranked
    /// providers as explicit fallbacks. With no request hints, configured order is retained.
    /// </summary>
    public sealed class LlmRouterAndFallbackService
    {
        private sealed class RouteEntry
        {
            public IAiAssistantProvider Provider;
            public LlmProviderRouteProfile Profile;
            public double? ObservedLatencyMs;
        }

        private readonly List<RouteEntry> _providers = new List<RouteEntry>();

        public void ClearProviders() => _providers.Clear();

        public void AddProvider(IAiAssistantProvider provider) => AddProvider(provider, new LlmProviderRouteProfile());

        public void AddProvider(IAiAssistantProvider provider, LlmProviderRouteProfile profile)
        {
            if (provider == null) throw new ArgumentNullException(nameof(provider));
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            if (!Finite(profile.QualityScore) || profile.QualityScore < 0 || profile.QualityScore > 5)
                throw new ArgumentOutOfRangeException(nameof(profile), "QualityScore must be between zero and five.");
            if (!Finite(profile.ExpectedLatencyMs) || profile.ExpectedLatencyMs < 0)
                throw new ArgumentOutOfRangeException(nameof(profile), "ExpectedLatencyMs must be finite and nonnegative.");
            if (!Finite(profile.CostPer1KTokens) || profile.CostPer1KTokens < 0)
                throw new ArgumentOutOfRangeException(nameof(profile), "CostPer1KTokens must be finite and nonnegative.");

            _providers.Add(new RouteEntry { Provider = provider, Profile = profile });
        }

        public Task<LlmRoutedResponse> ExecuteWithFallbackAsync(
            AiQueryRequest request,
            CancellationToken cancellationToken = default)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));

            var routed = new LlmRoutedResponse();
            if (_providers.Count == 0)
            {
                routed.Response = Failed("NO_PROVIDERS", "No LLM providers are configured in the routing chain.");
                return Task.FromResult(routed);
            }

            List<RouteEntry> candidates = SelectCandidates(request.Routing, out string routeError);
            if (candidates.Count == 0)
            {
                routed.Response = Failed("ROUTE_NO_MATCH", routeError);
                return Task.FromResult(routed);
            }
            return ExecuteCandidatesAsync(request, candidates, routed, cancellationToken);
        }

        private async Task<LlmRoutedResponse> ExecuteCandidatesAsync(
            AiQueryRequest request, List<RouteEntry> candidates, LlmRoutedResponse routed,
            CancellationToken cancellationToken)
        {
            for (int i = 0; i < candidates.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                RouteEntry entry = candidates[i];
                var sw = Stopwatch.StartNew();
                try
                {
                    AiQueryResponse response = await entry.Provider.QueryAsync(request, cancellationToken);
                    sw.Stop();
                    ObserveLatency(entry, sw.Elapsed.TotalMilliseconds);
                    bool succeeded = response != null && response.Status == AiRequestStatus.Succeeded;
                    routed.Attempts.Add(new LlmRouteAttempt
                    {
                        ProviderName = entry.Provider.ProviderName,
                        Succeeded = succeeded,
                        LatencyMs = sw.Elapsed.TotalMilliseconds,
                        ErrorMessage = succeeded ? string.Empty : (response?.Error?.Message ?? "Provider returned non-success status.")
                    });

                    if (succeeded)
                    {
                        routed.Response = response;
                        routed.SelectedProviderName = entry.Provider.ProviderName;
                        routed.UsedFallback = i > 0;
                        return routed;
                    }
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception exception)
                {
                    sw.Stop();
                    ObserveLatency(entry, sw.Elapsed.TotalMilliseconds);
                    routed.Attempts.Add(new LlmRouteAttempt
                    {
                        ProviderName = entry.Provider.ProviderName,
                        Succeeded = false,
                        LatencyMs = sw.Elapsed.TotalMilliseconds,
                        ErrorMessage = exception.Message
                    });
                }
            }

            routed.Response = Failed("ALL_PROVIDERS_FAILED", "All eligible providers in the routing chain failed.");
            return routed;
        }

        private List<RouteEntry> SelectCandidates(AiRoutingHints hints, out string error)
        {
            error = "No configured provider meets the requested capability, task, quality, cost, and latency constraints.";
            if (hints == null) return new List<RouteEntry>(_providers);

            LlmRoutingObjective objective = ParseObjective(hints.Objective);
            var eligible = new List<RouteEntry>();
            foreach (RouteEntry entry in _providers)
            {
                LlmProviderRouteProfile profile = entry.Profile;
                if (hints.RequireVision && !profile.SupportsVision) continue;
                if (hints.RequireToolCalling && !profile.SupportsToolCalling) continue;
                if (Finite(hints.MinimumQuality) && profile.QualityScore < Math.Max(0, hints.MinimumQuality)) continue;
                if (Finite(hints.MaximumCostPer1KTokens) && profile.CostPer1KTokens > hints.MaximumCostPer1KTokens) continue;
                double latency = entry.ObservedLatencyMs ?? profile.ExpectedLatencyMs;
                if (Finite(hints.MaximumExpectedLatencyMs) && latency > hints.MaximumExpectedLatencyMs) continue;
                if (!string.IsNullOrWhiteSpace(hints.TaskType) && profile.TaskTypes != null && profile.TaskTypes.Count > 0 &&
                    !profile.TaskTypes.Any(task => string.Equals(task, hints.TaskType.Trim(), StringComparison.OrdinalIgnoreCase))) continue;
                eligible.Add(entry);
            }

            if (eligible.Count > 1)
                eligible = eligible.OrderBy(entry => Score(entry, objective)).ToList();
            return eligible;
        }

        private static double Score(RouteEntry entry, LlmRoutingObjective objective)
        {
            double qualityPenalty = 5.0 - entry.Profile.QualityScore;
            double latency = entry.ObservedLatencyMs ?? entry.Profile.ExpectedLatencyMs;
            switch (objective)
            {
                case LlmRoutingObjective.HighestQuality: return qualityPenalty;
                case LlmRoutingObjective.LowestLatency: return latency;
                case LlmRoutingObjective.LowestCost: return entry.Profile.CostPer1KTokens;
                default:
                    // Normalize each declared measure to a bounded range so one unit system
                    // cannot dominate the others. Weights favor quality, then latency, then cost.
                    return qualityPenalty * 0.55 + Math.Min(latency / 60000.0, 1.0) * 0.30 +
                           Math.Min(entry.Profile.CostPer1KTokens / 100.0, 1.0) * 0.15;
            }
        }

        private static void ObserveLatency(RouteEntry entry, double latencyMs)
        {
            entry.ObservedLatencyMs = entry.ObservedLatencyMs.HasValue
                ? entry.ObservedLatencyMs.Value * 0.7 + latencyMs * 0.3
                : latencyMs;
        }

        private static LlmRoutingObjective ParseObjective(string value)
        {
            if (Enum.TryParse(value ?? string.Empty, true, out LlmRoutingObjective objective)) return objective;
            return LlmRoutingObjective.Balanced;
        }

        private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

        private static AiQueryResponse Failed(string code, string message) => new AiQueryResponse
        {
            Status = AiRequestStatus.Failed,
            Error = new AiError { Code = code, Message = message }
        };
    }
}
