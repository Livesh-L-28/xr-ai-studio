using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Providers;
using XRAI.Toolkit.Runtime.Validation;

namespace XRAI.Toolkit.VRBuilder.Editor.Services
{
    public sealed class ConnectionTestReport
    {
        public string ProviderMode { get; set; } = "mock"; // mock | controlled_rest | live
        public string ProviderName { get; set; } = string.Empty;
        public bool Initialized { get; set; }
        public bool ConnectivitySucceeded { get; set; }
        public bool ValidAiResponseSucceeded { get; set; }
        public string Status { get; set; } = string.Empty;
        public string ErrorCode { get; set; } = string.Empty;
        public string ErrorMessage { get; set; } = string.Empty;
        public double LatencyMs { get; set; }
        public bool BackendReportedVerified { get; set; }
        public bool IndependentlyVerified { get; set; }
    }

    public sealed class EnvironmentCredentialProvider : ICredentialProvider
    {
        private readonly string _envVarName;
        public EnvironmentCredentialProvider(string envVarName) => _envVarName = envVarName;
        public string GetBearerToken() => string.IsNullOrWhiteSpace(_envVarName) ? null : Environment.GetEnvironmentVariable(_envVarName);
    }

    /// <summary>
    /// Tests AI provider initialization, reachability, auth, contract validation, timeout/cancellation, and latency.
    /// Never substitutes mock responses for failed live requests.
    /// </summary>
    public static class ProviderConnectionTester
    {
        public static Task<ConnectionTestReport> TestAsync(
            bool useMock,
            string endpointUrl,
            float timeoutSeconds,
            string knowledgeBaseId,
            string bearerEnvVarName = null,
            bool isControlledRest = false,
            CancellationToken cancellationToken = default)
        {
            var opts = new LlmGenerationOptions
            {
                ProviderKind = useMock ? LlmProviderKind.Mock : LlmProviderKind.GenericRest,
                EndpointUrl = endpointUrl ?? string.Empty,
                TimeoutSeconds = timeoutSeconds > 0f ? timeoutSeconds : 10f,
                BearerEnvVarName = bearerEnvVarName
            };
            return TestLlmAsync(opts, knowledgeBaseId, "Connection health and contract check.", isControlledRest, cancellationToken);
        }

        public static async Task<ConnectionTestReport> TestLlmAsync(
            LlmGenerationOptions options,
            string knowledgeBaseId = "",
            string prompt = "Respond with a brief readiness confirmation.",
            bool isControlledRest = false,
            CancellationToken cancellationToken = default)
        {
            if (options == null) throw new ArgumentNullException(nameof(options));
            string mode = options.ProviderKind == LlmProviderKind.Mock
                ? "mock"
                : (isControlledRest ? "controlled_rest" : "live");

            IAiAssistantProvider provider;
            try
            {
                ICredentialProvider cred = !string.IsNullOrWhiteSpace(options.BearerEnvVarName)
                    ? new EnvironmentCredentialProvider(options.BearerEnvVarName)
                    : null;

                provider = options.ProviderKind switch
                {
                    LlmProviderKind.Mock => new MockAiAssistantProvider(),
                    LlmProviderKind.Ollama => new OllamaLlmProvider(options),
                    LlmProviderKind.OpenAiCompatible => new OpenAiCompatibleLlmProvider(options, cred),
                    _ => new RestAiAssistantProvider(new AiRuntimeConfiguration
                    {
                        EndpointUrl = options.EndpointUrl ?? string.Empty,
                        TimeoutSeconds = options.TimeoutSeconds > 0f ? options.TimeoutSeconds : 10f,
                        KnowledgeBaseId = knowledgeBaseId ?? string.Empty
                    }, cred)
                };
            }
            catch (Exception ex)
            {
                return new ConnectionTestReport
                {
                    ProviderMode = mode,
                    Initialized = false,
                    Status = "InitFailed",
                    ErrorCode = "INIT_ERROR",
                    ErrorMessage = ex.Message
                };
            }

            var req = new AiQueryRequest
            {
                SessionId = "conn-test",
                KnowledgeBaseId = knowledgeBaseId ?? string.Empty,
                Question = string.IsNullOrWhiteSpace(prompt) ? "Connection health check." : prompt
            };

            var sw = Stopwatch.StartNew();
            AiQueryResponse resp;
            try
            {
                resp = await provider.QueryAsync(req, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                sw.Stop();
                return new ConnectionTestReport
                {
                    ProviderMode = mode,
                    ProviderName = provider.ProviderName,
                    Initialized = true,
                    Status = AiRequestStatus.Cancelled.ToString(),
                    ErrorCode = "CANCELLED",
                    ErrorMessage = "Connection test was cancelled.",
                    LatencyMs = sw.Elapsed.TotalMilliseconds
                };
            }
            catch (Exception ex)
            {
                sw.Stop();
                return new ConnectionTestReport
                {
                    ProviderMode = mode,
                    ProviderName = provider.ProviderName,
                    Initialized = true,
                    Status = AiRequestStatus.Failed.ToString(),
                    ErrorCode = "EXCEPTION",
                    ErrorMessage = ex.Message,
                    LatencyMs = sw.Elapsed.TotalMilliseconds
                };
            }
            sw.Stop();

            bool transportOk = resp != null && (resp.Status == AiRequestStatus.Succeeded || resp.Status == AiRequestStatus.ClarificationRequired);
            ValidationOutcome val = AiResponseValidator.Validate(req, resp, isTransportSuccess: transportOk);
            bool connectivityOk = resp != null && resp.Error?.Code != "INVALID_URL" && resp.Error?.Code != "TRANSPORT_ERROR" && resp.Error?.Code != "REQUEST_TIMEOUT";

            return new ConnectionTestReport
            {
                ProviderMode = mode,
                ProviderName = provider.ProviderName,
                Initialized = true,
                ConnectivitySucceeded = connectivityOk,
                ValidAiResponseSucceeded = transportOk && val.IsValid,
                Status = resp != null ? resp.Status.ToString() : "Null",
                ErrorCode = resp?.Error?.Code ?? string.Empty,
                ErrorMessage = resp?.Error?.Message ?? (val.IsValid ? string.Empty : string.Join("; ", val.Issues)),
                LatencyMs = resp != null && resp.LatencyMs > 0 ? resp.LatencyMs : sw.Elapsed.TotalMilliseconds,
                BackendReportedVerified = val.BackendReportedVerified,
                IndependentlyVerified = val.IndependentlyVerified
            };
        }
    }
}
