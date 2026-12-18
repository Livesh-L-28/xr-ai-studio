using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using XRAI.Toolkit.Runtime.Contracts;

namespace XRAI.Toolkit.Runtime.Providers
{
    /// <summary>
    /// Deterministic test-only AI provider. Never used as a silent fallback for live REST requests.
    /// </summary>
    public sealed class MockAiAssistantProvider : IAiAssistantProvider
    {
        private readonly bool _shouldFail;
        private readonly int _simulatedDelayMs;

        public string ProviderName => "MockAiAssistantProvider";

        public MockAiAssistantProvider(bool shouldFail = false, int simulatedDelayMs = 0)
        {
            _shouldFail = shouldFail;
            _simulatedDelayMs = Math.Max(0, simulatedDelayMs);
        }

        public async Task<AiQueryResponse> QueryAsync(AiQueryRequest request, CancellationToken cancellationToken)
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            var sw = Stopwatch.StartNew();
            if (_simulatedDelayMs > 0)
            {
                await Task.Delay(_simulatedDelayMs, cancellationToken);
            }
            cancellationToken.ThrowIfCancellationRequested();
            sw.Stop();

            if (_shouldFail)
            {
                return new AiQueryResponse
                {
                    ContractVersion = request.ContractVersion,
                    RequestId = request.RequestId,
                    SessionId = request.SessionId,
                    ContextId = request.Context?.ContextId,
                    Status = AiRequestStatus.Failed,
                    ResponseOrigin = "mock_test_provider",
                    VerificationStatus = "mock_unverified",
                    BackendVerified = false,
                    Error = new AiError
                    {
                        Code = "MOCK_FORCED_FAILURE",
                        Message = "Deterministic mock failure for testing.",
                        IsRetryable = false
                    },
                    LatencyMs = sw.Elapsed.TotalMilliseconds
                };
            }

            return new AiQueryResponse
            {
                ContractVersion = request.ContractVersion,
                RequestId = request.RequestId,
                SessionId = request.SessionId,
                ContextId = request.Context?.ContextId,
                Status = AiRequestStatus.Succeeded,
                Answer = $"[MOCK TEST RESPONSE] Received question: {request.Question}",
                SpeechText = "Mock test response.",
                Citations = new List<AiCitation>
                {
                    new AiCitation
                    {
                        ChunkId = "MOCK_CHUNK_01",
                        SectionTitle = "Mock Test Section",
                        PageLabel = "1",
                        SourceId = "MOCK_SOURCE"
                    }
                },
                ResponseOrigin = "mock_test_provider",
                VerificationStatus = "mock_unverified",
                BackendVerified = false,
                LatencyMs = sw.Elapsed.TotalMilliseconds
            };
        }
    }
}
