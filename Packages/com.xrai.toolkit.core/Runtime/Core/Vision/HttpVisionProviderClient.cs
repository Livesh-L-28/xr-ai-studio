using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using XRAI.Toolkit.Runtime.Vision;

namespace XRAI.Toolkit.Runtime.Vision
{
    /// <summary>
    /// Real HTTP client implementing IVisionProvider for optional external VLM, YOLO,
    /// classification, segmentation, and OCR inference services.
    /// Zero model weights are bundled in com.xrai.toolkit.core.
    /// </summary>
    public sealed class HttpVisionProviderClient : IVisionProvider, IDisposable
    {
        private readonly HttpClient _http;
        private readonly string _endpointUrl;
        private readonly SpatialGroundingLabelMap _labelMap;
        private readonly string _tokenEnvVar;

        public string ProviderId { get; }

        public HttpVisionProviderClient(
            string providerId,
            string endpointUrl,
            SpatialGroundingLabelMap labelMap = null,
            HttpMessageHandler handler = null,
            TimeSpan? timeout = null,
            string tokenEnvVar = null)
        {
            if (!Uri.TryCreate(endpointUrl, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttps && !(uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback)) ||
                !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
                throw new ArgumentException("Use HTTPS or loopback HTTP without embedded credentials, query or fragment.");
            ProviderId = string.IsNullOrWhiteSpace(providerId) ? "http_vision" : providerId.Trim();
            _endpointUrl = endpointUrl.Trim();
            _labelMap = labelMap;
            _tokenEnvVar = tokenEnvVar;
            _http = handler != null ? new HttpClient(handler, disposeHandler: false) : new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
            _http.Timeout = timeout ?? TimeSpan.FromSeconds(30);
        }

        public bool SupportsTask(VisionTaskKind task) => true;

        public async Task<VisionAnalysisResult> AnalyzeAsync(VisionFrameRequest request, CancellationToken cancellationToken = default)
        {
            if (request == null || request.ImageBytes == null || request.ImageBytes.Length == 0)
                return new VisionAnalysisResult { Succeeded = false, ErrorMessage = "ImageBytes are required." };
            if (request.ImageBytes.Length > 20 * 1024 * 1024)
                return new VisionAnalysisResult { Succeeded = false, ErrorMessage = "ImageBytes exceed the 20 MiB vision request limit." };

            var payload = new JObject
            {
                ["task"] = request.Task.ToString(),
                ["prompt"] = request.Prompt ?? string.Empty,
                ["mime_type"] = request.MimeType ?? "image/png",
                ["confidence_threshold"] = request.ConfidenceThreshold,
                ["image_base64"] = Convert.ToBase64String(request.ImageBytes)
            };

            using (var message = new HttpRequestMessage(HttpMethod.Post, _endpointUrl))
            {
                if (!string.IsNullOrWhiteSpace(_tokenEnvVar))
                {
                    string token = Environment.GetEnvironmentVariable(_tokenEnvVar);
                    if (string.IsNullOrWhiteSpace(token)) throw new InvalidOperationException("Configured vision credential is not available.");
                    message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                }
                message.Content = new StringContent(payload.ToString(Formatting.None), Encoding.UTF8, "application/json");
                using (var response = await _http.SendAsync(message, cancellationToken).ConfigureAwait(false))
                {
                response.EnsureSuccessStatusCode();
                string json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                var result = JsonConvert.DeserializeObject<VisionAnalysisResult>(json) ?? new VisionAnalysisResult();
                result.Task = request.Task;
                _labelMap?.ApplyTo(result);
                return result;
                }
            }
        }

        public void Dispose() => _http?.Dispose();
    }
}
