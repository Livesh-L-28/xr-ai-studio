using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.IO;
using XRAI.Toolkit.Runtime.Providers;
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
        private readonly ICredentialProvider _credentials;

        public XraiToolDescriptor Descriptor { get; }

        public RestAndWebhookExecutor(
            string toolId,
            string displayName,
            string url,
            string httpMethod = "POST",
            bool isWebhook = false,
            bool requiresHumanConfirmation = true,
            HttpMessageHandler handler = null,
            ICredentialProvider credentialProvider = null)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) || !string.IsNullOrEmpty(uri.UserInfo) ||
                (uri.Scheme == Uri.UriSchemeHttp && !uri.IsLoopback))
                throw new ArgumentException("Use credential-free HTTPS endpoints or loopback HTTP.");

            _url = url;
            _method = string.IsNullOrWhiteSpace(httpMethod) ? "POST" : httpMethod.ToUpperInvariant();
            _http = handler != null ? new HttpClient(handler, disposeHandler: false) : new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
            _credentials = credentialProvider;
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

            cancellationToken.ThrowIfCancellationRequested();
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            using (var req = new HttpRequestMessage(new HttpMethod(_method), _url))
            {
                deadline.CancelAfter(TimeSpan.FromSeconds(15));
                if (_credentials != null)
                {
                    string token = _credentials.GetBearerToken();
                    if (string.IsNullOrWhiteSpace(token))
                        return new XraiToolExecutionResult { Rejected = true, ErrorMessage = "Tool credential is not configured." };
                    req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                }
                if (_method != "GET" && _method != "HEAD")
                    req.Content = new StringContent(bodyJson, Encoding.UTF8, "application/json");

                using (var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false))
                {
                    string text;
                    using (var stream = await resp.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    using (deadline.Token.Register(() => stream.Dispose()))
                    using (var reader = new StreamReader(stream, Encoding.UTF8))
                    {
                        var output = new StringBuilder();
                        char[] buffer = new char[4096];
                        int count;
                        while ((count = await reader.ReadAsync(buffer, 0, buffer.Length).ConfigureAwait(false)) > 0)
                        {
                            deadline.Token.ThrowIfCancellationRequested();
                            if (output.Length + count > 1048576) throw new InvalidDataException("Tool response exceeds the 1 MiB character limit.");
                            output.Append(buffer, 0, count);
                        }
                        deadline.Token.ThrowIfCancellationRequested();
                        text = output.ToString();
                    }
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
