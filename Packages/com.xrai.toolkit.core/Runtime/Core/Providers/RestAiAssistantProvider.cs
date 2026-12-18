using System;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.Networking;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Validation;

namespace XRAI.Toolkit.Runtime.Providers
{
    /// <summary>
    /// Non-blocking UnityWebRequest-based REST provider implementing the generic XR AI Toolkit contract.
    /// Must be invoked from the Unity main thread.
    /// </summary>
    public sealed class RestAiAssistantProvider : IAiAssistantProvider
    {
        private readonly AiRuntimeConfiguration _config;
        private readonly ICredentialProvider _credentialProvider;

        public string ProviderName => "RestAiAssistantProvider";

        public RestAiAssistantProvider(AiRuntimeConfiguration config, ICredentialProvider credentialProvider = null)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _credentialProvider = credentialProvider;
        }

        public async Task<AiQueryResponse> QueryAsync(AiQueryRequest request, CancellationToken cancellationToken)
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            if (string.IsNullOrWhiteSpace(_config.EndpointUrl) ||
                !Uri.TryCreate(_config.EndpointUrl, UriKind.Absolute, out Uri parsedUri) ||
                (parsedUri.Scheme != Uri.UriSchemeHttp && parsedUri.Scheme != Uri.UriSchemeHttps))
            {
                return BuildErrorResponse(request, AiRequestStatus.Failed, "INVALID_URL", "EndpointUrl must be a valid absolute http or https URL.", 0);
            }

            var sw = Stopwatch.StartNew();
            string payloadJson = JsonConvert.SerializeObject(request);
            byte[] bodyBytes = Encoding.UTF8.GetBytes(payloadJson);

            using (var webRequest = new UnityWebRequest(_config.EndpointUrl, UnityWebRequest.kHttpVerbPOST))
            {
                webRequest.uploadHandler = new UploadHandlerRaw(bodyBytes);
                webRequest.downloadHandler = new DownloadHandlerBuffer();
                webRequest.SetRequestHeader("Content-Type", "application/json");
                webRequest.SetRequestHeader("Accept", "application/json");

                string token = _credentialProvider?.GetBearerToken();
                if (!string.IsNullOrWhiteSpace(token))
                {
                    webRequest.SetRequestHeader("Authorization", $"Bearer {token}");
                }

                float timeoutSec = _config.TimeoutSeconds > 0f ? _config.TimeoutSeconds : 30f;
                UnityWebRequestAsyncOperation op = webRequest.SendWebRequest();

                while (!op.isDone)
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        webRequest.Abort();
                        sw.Stop();
                        return BuildErrorResponse(request, AiRequestStatus.Cancelled, "REQUEST_CANCELLED", "Request was cancelled.", sw.Elapsed.TotalMilliseconds);
                    }

                    if (sw.Elapsed.TotalSeconds >= timeoutSec)
                    {
                        webRequest.Abort();
                        sw.Stop();
                        return BuildErrorResponse(request, AiRequestStatus.TimedOut, "REQUEST_TIMEOUT", $"Request timed out after {timeoutSec:0.##}s.", sw.Elapsed.TotalMilliseconds, true);
                    }

                    await Task.Yield();
                }

                sw.Stop();

                if (cancellationToken.IsCancellationRequested)
                {
                    return BuildErrorResponse(request, AiRequestStatus.Cancelled, "REQUEST_CANCELLED", "Request was cancelled.", sw.Elapsed.TotalMilliseconds);
                }

                long statusCode = webRequest.responseCode;
                if (webRequest.result == UnityWebRequest.Result.ConnectionError ||
                    webRequest.result == UnityWebRequest.Result.DataProcessingError)
                {
                    return BuildErrorResponse(request, AiRequestStatus.Failed, "TRANSPORT_ERROR", webRequest.error ?? "Connection error.", sw.Elapsed.TotalMilliseconds, true);
                }

                string rawBody = webRequest.downloadHandler?.text ?? string.Empty;
                if (statusCode < 200 || statusCode >= 300)
                {
                    return BuildErrorResponse(
                        request,
                        AiRequestStatus.Failed,
                        $"HTTP_{statusCode}",
                        $"Server returned HTTP {statusCode}.",
                        sw.Elapsed.TotalMilliseconds,
                        statusCode >= 500,
                        rawBody.Length > 256 ? rawBody.Substring(0, 256) : rawBody);
                }

                if (string.IsNullOrWhiteSpace(rawBody))
                {
                    return BuildErrorResponse(request, AiRequestStatus.ValidationFailed, "EMPTY_RESPONSE", "Server returned an empty response body.", sw.Elapsed.TotalMilliseconds);
                }

                AiQueryResponse parsed;
                try
                {
                    parsed = JsonConvert.DeserializeObject<AiQueryResponse>(rawBody);
                }
                catch (JsonException ex)
                {
                    return BuildErrorResponse(request, AiRequestStatus.ValidationFailed, "INVALID_JSON", $"Invalid JSON response: {ex.Message}", sw.Elapsed.TotalMilliseconds);
                }

                if (parsed == null)
                {
                    return BuildErrorResponse(request, AiRequestStatus.ValidationFailed, "NULL_RESPONSE", "Deserialized response was null.", sw.Elapsed.TotalMilliseconds);
                }

                parsed.LatencyMs = sw.Elapsed.TotalMilliseconds;
                ValidationOutcome validation = AiResponseValidator.Validate(request, parsed, isTransportSuccess: true);
                if (!validation.IsValid)
                {
                    return BuildErrorResponse(
                        request,
                        AiRequestStatus.ValidationFailed,
                        "SCHEMA_VALIDATION_FAILED",
                        string.Join(" ", validation.Issues),
                        sw.Elapsed.TotalMilliseconds);
                }

                return parsed;
            }
        }

        private static AiQueryResponse BuildErrorResponse(
            AiQueryRequest request,
            AiRequestStatus status,
            string code,
            string message,
            double latencyMs,
            bool isRetryable = false,
            string details = null)
        {
            return new AiQueryResponse
            {
                ContractVersion = request.ContractVersion,
                RequestId = request.RequestId,
                SessionId = request.SessionId,
                ContextId = request.Context?.ContextId,
                Status = status,
                ResponseOrigin = "rest_client_error",
                VerificationStatus = "unverified",
                BackendVerified = false,
                LatencyMs = latencyMs,
                Error = new AiError
                {
                    Code = code,
                    Message = message,
                    Details = details,
                    IsRetryable = isRetryable
                }
            };
        }
    }
}
