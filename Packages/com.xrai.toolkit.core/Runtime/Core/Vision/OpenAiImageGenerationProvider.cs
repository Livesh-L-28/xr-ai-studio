using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace XRAI.Toolkit.Runtime.Vision
{
    /// <summary>
    /// OpenAI GPT Image adapter for the shared image-generation contract.
    /// Credentials are resolved at call time from XRAI_OPENAI_API_KEY unless supplied by a trusted host.
    /// </summary>
    public sealed class OpenAiImageGenerationProvider : IImageGenerationProvider, IDisposable
    {
        public const string ApiKeyEnvironmentVariable = "XRAI_OPENAI_API_KEY";
        private const string DefaultEndpoint = "https://api.openai.com/v1/images/generations";
        private readonly HttpClient _client;
        private readonly bool _ownsClient;
        private readonly string _endpoint;
        private readonly string _model;
        private readonly Func<string> _apiKeyResolver;

        public string ProviderId => "openai-image";

        public OpenAiImageGenerationProvider(string model = "gpt-image-2.6-flare", string endpoint = null,
            HttpMessageHandler handler = null, Func<string> apiKeyResolver = null, TimeSpan? timeout = null)
        {
            _model = string.IsNullOrWhiteSpace(model) ? "gpt-image-2.6-flare" : model.Trim();
            _endpoint = string.IsNullOrWhiteSpace(endpoint) ? DefaultEndpoint : endpoint.Trim();
            if (!Uri.TryCreate(_endpoint, UriKind.Absolute, out Uri uri) || uri.Scheme != Uri.UriSchemeHttps ||
                !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
                throw new ArgumentException("Image generation endpoint must be an HTTPS URL without embedded credentials or query data.", nameof(endpoint));
            _apiKeyResolver = apiKeyResolver ?? (() => Environment.GetEnvironmentVariable(ApiKeyEnvironmentVariable));
            _client = handler == null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
            _ownsClient = true;
            _client.Timeout = timeout ?? TimeSpan.FromSeconds(120);
        }

        public async Task<ImageGenerationResult> GenerateAsync(ImageGenerationRequest request, CancellationToken cancellationToken = default)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            if (string.IsNullOrWhiteSpace(request.Prompt))
                return Failure("Image prompt is required.");
            if (!IsSupportedSize(request.Width, request.Height))
                return Failure("Image dimensions must be multiples of 16, at most 3840 pixels per edge, between 1:3 and 3:1 aspect ratio, and within supported pixel limits.");
            string apiKey = _apiKeyResolver?.Invoke();
            if (string.IsNullOrWhiteSpace(apiKey))
                return Failure("OpenAI image generation credentials are not configured.");

            var payload = new JObject
            {
                ["model"] = _model,
                ["prompt"] = request.Prompt,
                ["n"] = 1,
                ["size"] = request.Width + "x" + request.Height,
                ["output_format"] = "png"
            };
            try
            {
                using (var message = new HttpRequestMessage(HttpMethod.Post, _endpoint))
                {
                    message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey.Trim());
                    message.Content = new StringContent(payload.ToString(Newtonsoft.Json.Formatting.None), Encoding.UTF8, "application/json");
                    using (HttpResponseMessage response = await _client.SendAsync(message, HttpCompletionOption.ResponseContentRead, cancellationToken).ConfigureAwait(false))
                    {
                        if (!response.IsSuccessStatusCode)
                            return Failure("OpenAI image generation returned HTTP " + (int)response.StatusCode + ".");
                        string body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        JObject json;
                        try { json = JObject.Parse(body); }
                        catch (Newtonsoft.Json.JsonException) { return Failure("OpenAI image generation returned invalid JSON."); }
                        string encoded = (string)json["data"]?[0]?["b64_json"];
                        if (string.IsNullOrWhiteSpace(encoded))
                            return Failure("OpenAI image generation response did not contain image bytes.");
                        byte[] bytes;
                        try { bytes = Convert.FromBase64String(encoded); }
                        catch (FormatException) { return Failure("OpenAI image generation returned malformed image data."); }
                        if (!HasPngSignature(bytes))
                            return Failure("OpenAI image generation returned data that is not a PNG image.");
                        return new ImageGenerationResult { Succeeded = true, ImageBytes = bytes, MimeType = "image/png" };
                    }
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (TaskCanceledException) { return Failure("OpenAI image generation request timed out."); }
            catch (HttpRequestException) { return Failure("OpenAI image generation request failed. Check network and endpoint configuration."); }
        }

        private static bool IsSupportedSize(int width, int height)
        {
            if (width < 1 || height < 1 || width > 3840 || height > 3840 || width % 16 != 0 || height % 16 != 0) return false;
            long pixels = (long)width * height;
            double ratio = (double)width / height;
            return pixels >= 655360 && pixels <= 8294400 && ratio >= 1.0 / 3.0 && ratio <= 3.0;
        }

        private static bool HasPngSignature(byte[] bytes)
            => bytes != null && bytes.Length >= 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4e && bytes[3] == 0x47 &&
               bytes[4] == 0x0d && bytes[5] == 0x0a && bytes[6] == 0x1a && bytes[7] == 0x0a;

        private static ImageGenerationResult Failure(string message)
            => new ImageGenerationResult { Succeeded = false, ImageBytes = Array.Empty<byte>(), ErrorMessage = message };

        public void Dispose()
        {
            if (_ownsClient) _client?.Dispose();
        }
    }
}
