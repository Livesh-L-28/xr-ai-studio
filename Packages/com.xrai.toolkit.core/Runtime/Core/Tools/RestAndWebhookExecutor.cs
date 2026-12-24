using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace XRAI.Toolkit.Runtime.Tools
{
    /// <summary>
    /// Authorized REST API / Webhook tool handler compatible with XraiToolRegistry.
    /// Restricts URLs to http/https schemes and supports dry-run execution without outbound calls.
    /// </summary>
    public sealed class RestAndWebhookExecutor : IXraiToolHandler, IDisposable
    {
        private readonly HttpClient _http;
        private readonly string _url;
        private readonly string _method;

        public XraiToolDescriptor Descriptor { get; }

        public RestAndWebhookExecutor(
            string toolId,
            string displayName,
            string url,
            string httpMethod = "POST",
            bool isWebhook = false,
            bool requiresHumanConfirmation = true,
            HttpMessageHandler handler = null)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                throw new ArgumentException("Only absolute http/https URLs are permitted.");

            _url = url;
            _method = string.IsNullOrWhiteSpace(httpMethod) ? "POST" : httpMethod.ToUpperInvariant();
            _http = handler != null ? new HttpClient(handler, disposeHandler: false) : new HttpClient();
            _http.Timeout = TimeSpan.FromSeconds(15);

            Descriptor = new XraiToolDescriptor
            {
                ToolId = toolId,
                DisplayName = displayName,
                Kind = isWebhook ? XraiToolKind.Webhook : XraiToolKind.RestApi,
                RequiresHumanConfirmation = requiresHumanConfirmation
            };
        }

        public async Task<XraiToolExecutionResult> ExecuteAsync(
            IReadOnlyDictionary<string, string> parameters,
            bool dryRun,
            CancellationToken cancellationToken)
        {
            string bodyJson = JsonConvert.SerializeObject(parameters ?? new Dictionary<string, string>());
            if (dryRun)
            {
                return new XraiToolExecutionResult
                {
                    Succeeded = true,
                    DryRun = true,
                    Output = $"DRY_RUN {_method} {_url} {bodyJson}"
                };
            }

            using (var req = new HttpRequestMessage(new HttpMethod(_method), _url))
            {
                if (_method != "GET" && _method != "HEAD")
                    req.Content = new StringContent(bodyJson, Encoding.UTF8, "application/json");

                using (var resp = await _http.SendAsync(req, cancellationToken).ConfigureAwait(false))
                {
                    string text = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                    return new XraiToolExecutionResult
                    {
                        Succeeded = resp.IsSuccessStatusCode,
                        Rejected = false,
                        Output = text,
                        ErrorMessage = resp.IsSuccessStatusCode ? string.Empty : $"HTTP {(int)resp.StatusCode}: {resp.ReasonPhrase}"
                    };
                }
            }
        }

        public void Dispose() => _http?.Dispose();
    }
}
