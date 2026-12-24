using System;
using System.Net.Http;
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

        public string ProviderId { get; }

        public HttpVisionProviderClient(
            string providerId,
            string endpointUrl,
            SpatialGroundingLabelMap labelMap = null,
            HttpMessageHandler handler = null,
            TimeSpan? timeout = null)
        {
            if (string.IsNullOrWhiteSpace(endpointUrl))
                throw new ArgumentException("Vision service endpoint URL is required.");
            ProviderId = string.IsNullOrWhiteSpace(providerId) ? "http_vision" : providerId.Trim();
            _endpointUrl = endpointUrl.Trim();
            _labelMap = labelMap;
            _http = handler != null ? new HttpClient(handler, disposeHandler: false) : new HttpClient();
            _http.Timeout = timeout ?? TimeSpan.FromSeconds(30);
        }

        public bool SupportsTask(VisionTaskKind task) => true;

        public async Task<VisionAnalysisResult> AnalyzeAsync(VisionFrameRequest request, CancellationToken cancellationToken = default)
        {
            if (request == null || request.ImageBytes == null || request.ImageBytes.Length == 0)
                return new VisionAnalysisResult { Succeeded = false, ErrorMessage = "ImageBytes are required." };

            var payload = new JObject
            {
                ["task"] = request.Task.ToString(),
                ["prompt"] = request.Prompt ?? string.Empty,
                ["mime_type"] = request.MimeType ?? "image/png",
                ["confidence_threshold"] = request.ConfidenceThreshold,
                ["image_base64"] = Convert.ToBase64String(request.ImageBytes)
            };

            using (var content = new StringContent(payload.ToString(Formatting.None), Encoding.UTF8, "application/json"))
            using (var response = await _http.PostAsync(_endpointUrl, content, cancellationToken).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                string json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                var result = JsonConvert.DeserializeObject<VisionAnalysisResult>(json) ?? new VisionAnalysisResult();
                result.Task = request.Task;
                _labelMap?.ApplyTo(result);
                return result;
            }
        }

        public void Dispose() => _http?.Dispose();
    }
}
