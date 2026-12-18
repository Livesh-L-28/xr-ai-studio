using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using XRAI.Toolkit.Runtime.Contracts;

namespace XRAI.Toolkit.Runtime.Providers
{
    public interface IStreamingAiProvider : IAiAssistantProvider
    {
        Task<AiQueryResponse> QueryStreamingAsync(AiQueryRequest request, Action<string> onTokenDelta, CancellationToken cancellationToken);
    }

    [Serializable]
    public sealed class ProviderCapabilities
    {
        public bool SupportsStreaming;
        public bool SupportsVision;
        public bool SupportsToolCalling;
        public bool SupportsModelDiscovery;
        public bool IsLocalPrivacySafe;
    }

    public interface ICapabilityAwareProvider
    {
        ProviderCapabilities Capabilities { get; }
    }

    [Serializable]
    public sealed class RetryPolicy
    {
        public int MaxRetries = 2;
        public int BaseDelayMs = 250;
        public bool RetryOnTimeout = true;
        public bool RetryOnTransientTransportError = true;
    }

    /// <summary>
    /// Executes AI requests with bounded concurrency/queueing, retry policies,
    /// cancellation, and alive-target guards (preventing stale updates to destroyed objects).
    /// Never silently falls back to MockAiAssistantProvider.
    /// </summary>
    public sealed class ReliableAiExecutor
    {
        private readonly SemaphoreSlim _concurrencyGate;
        private readonly int _maxQueueDepth;
        private int _queuedCount;

        public ReliableAiExecutor(int maxConcurrent = 1, int maxQueueDepth = 8)
        {
            _concurrencyGate = new SemaphoreSlim(Math.Max(1, maxConcurrent), Math.Max(1, maxConcurrent));
            _maxQueueDepth = Math.Max(1, maxQueueDepth);
        }

        public async Task<AiQueryResponse> ExecuteAsync(
            IAiAssistantProvider provider,
            AiQueryRequest request,
            RetryPolicy retryPolicy = null,
            Func<bool> isTargetAlive = null,
            CancellationToken cancellationToken = default)
        {
            if (provider == null) throw new ArgumentNullException(nameof(provider));
            if (request == null) throw new ArgumentNullException(nameof(request));

            int currentQueue = Interlocked.Increment(ref _queuedCount);
            if (currentQueue > _maxQueueDepth)
            {
                Interlocked.Decrement(ref _queuedCount);
                return new AiQueryResponse
                {
                    ContractVersion = request.ContractVersion,
                    RequestId = request.RequestId,
                    SessionId = request.SessionId,
                    Status = AiRequestStatus.Failed,
                    ResponseOrigin = provider.ProviderName,
                    Error = new AiError { Code = "QUEUE_FULL", Message = $"Bounded request queue full ({_maxQueueDepth}).", IsRetryable = true }
                };
            }

            try
            {
                await _concurrencyGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                Interlocked.Decrement(ref _queuedCount);
                return new AiQueryResponse
                {
                    ContractVersion = request.ContractVersion,
                    RequestId = request.RequestId,
                    SessionId = request.SessionId,
                    Status = AiRequestStatus.Cancelled,
                    ResponseOrigin = provider.ProviderName,
                    Error = new AiError { Code = "REQUEST_CANCELLED", Message = "Request cancelled while queued." }
                };
            }

            try
            {
                RetryPolicy policy = retryPolicy ?? new RetryPolicy { MaxRetries = 0 };
                AiQueryResponse lastResp = null;

                for (int attempt = 0; attempt <= Math.Max(0, policy.MaxRetries); attempt++)
                {
                    if (cancellationToken.IsCancellationRequested || (isTargetAlive != null && !isTargetAlive()))
                    {
                        return new AiQueryResponse
                        {
                            ContractVersion = request.ContractVersion,
                            RequestId = request.RequestId,
                            SessionId = request.SessionId,
                            Status = AiRequestStatus.Cancelled,
                            ResponseOrigin = provider.ProviderName,
                            Error = new AiError { Code = "TARGET_OR_TOKEN_CANCELLED", Message = "Cancelled or target object destroyed." }
                        };
                    }

                    lastResp = await provider.QueryAsync(request, cancellationToken).ConfigureAwait(false);
                    if (lastResp != null && (lastResp.Status == AiRequestStatus.Succeeded || lastResp.Status == AiRequestStatus.ClarificationRequired))
                    {
                        if (isTargetAlive != null && !isTargetAlive())
                        {
                            lastResp.Status = AiRequestStatus.RejectedStale;
                            lastResp.Error = new AiError { Code = "STALE_TARGET_DESTROYED", Message = "Target object destroyed before response delivery." };
                        }
                        return lastResp;
                    }

                    bool shouldRetry = lastResp != null &&
                        ((lastResp.Status == AiRequestStatus.TimedOut && policy.RetryOnTimeout) ||
                         (lastResp.Status == AiRequestStatus.Failed && policy.RetryOnTransientTransportError && (lastResp.Error?.IsRetryable ?? false)));
                    if (!shouldRetry || attempt == policy.MaxRetries) break;

                    await Task.Delay(policy.BaseDelayMs * (attempt + 1), cancellationToken).ConfigureAwait(false);
                }

                return lastResp;
            }
            finally
            {
                _concurrencyGate.Release();
                Interlocked.Decrement(ref _queuedCount);
            }
        }
    }

    /// <summary>
    /// Selects providers by required capabilities and enforces explicit opt-in fallback
    /// without silently changing privacy or cost characteristics.
    /// </summary>
    public static class CapabilityProviderRouter
    {
        public static IAiAssistantProvider SelectProvider(
            IEnumerable<IAiAssistantProvider> candidates,
            bool requireVision = false,
            bool requireStreaming = false,
            bool requireLocalPrivacy = false)
        {
            if (candidates == null) return null;
            foreach (IAiAssistantProvider p in candidates)
            {
                if (p == null) continue;
                ProviderCapabilities caps = (p as ICapabilityAwareProvider)?.Capabilities ?? new ProviderCapabilities();
                if (requireVision && !caps.SupportsVision) continue;
                if (requireStreaming && !caps.SupportsStreaming) continue;
                if (requireLocalPrivacy && !caps.IsLocalPrivacySafe) continue;
                return p;
            }
            return null;
        }
    }
}
