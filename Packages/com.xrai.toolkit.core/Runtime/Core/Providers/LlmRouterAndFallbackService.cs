using System;
using System.Collections.Generic;
using System.Diagnostics;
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

    public sealed class LlmRoutedResponse
    {
        public AiQueryResponse Response;
        public string SelectedProviderName = string.Empty;
        public bool UsedFallback;
        public List<LlmRouteAttempt> Attempts = new List<LlmRouteAttempt>();
    }

    /// <summary>
    /// Routes LLM requests across an ordered list of providers with explicit fallback,
    /// per-provider attempt diagnostics, and cancellation support.
    /// Never silently falls back to a mock provider unless explicitly included in the chain.
    /// </summary>
    public sealed class LlmRouterAndFallbackService
    {
        private readonly List<IAiAssistantProvider> _providers = new List<IAiAssistantProvider>();

        public void AddProvider(IAiAssistantProvider provider)
        {
            if (provider == null) throw new ArgumentNullException(nameof(provider));
            _providers.Add(provider);
        }

        public async Task<LlmRoutedResponse> ExecuteWithFallbackAsync(
            AiQueryRequest request,
            CancellationToken cancellationToken = default)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            var routed = new LlmRoutedResponse();

            if (_providers.Count == 0)
            {
                routed.Response = new AiQueryResponse
                {
                    Status = AiRequestStatus.Failed,
                    Error = new AiError { Code = "NO_PROVIDERS", Message = "No LLM providers are configured in the routing chain." }
                };
                return routed;
            }

            for (int i = 0; i < _providers.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                IAiAssistantProvider p = _providers[i];
                var sw = Stopwatch.StartNew();
                try
                {
                    AiQueryResponse res = await p.QueryAsync(request, cancellationToken);
                    sw.Stop();

                    bool ok = res != null && res.Status == AiRequestStatus.Succeeded;
                    routed.Attempts.Add(new LlmRouteAttempt
                    {
                        ProviderName = p.ProviderName,
                        Succeeded = ok,
                        LatencyMs = sw.Elapsed.TotalMilliseconds,
                        ErrorMessage = ok ? string.Empty : (res?.Error?.Message ?? "Provider returned non-success status.")
                    });

                    if (ok)
                    {
                        routed.Response = res;
                        routed.SelectedProviderName = p.ProviderName;
                        routed.UsedFallback = i > 0;
                        return routed;
                    }
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    sw.Stop();
                    routed.Attempts.Add(new LlmRouteAttempt
                    {
                        ProviderName = p.ProviderName,
                        Succeeded = false,
                        LatencyMs = sw.Elapsed.TotalMilliseconds,
                        ErrorMessage = ex.Message
                    });
                }
            }

            routed.Response = new AiQueryResponse
            {
                Status = AiRequestStatus.Failed,
                Error = new AiError { Code = "ALL_PROVIDERS_FAILED", Message = "All configured providers in the routing chain failed." }
            };
            return routed;
        }
    }
}
