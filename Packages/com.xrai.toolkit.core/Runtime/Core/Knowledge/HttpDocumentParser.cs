using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace XRAI.Toolkit.Runtime.Knowledge
{
    /// <summary>Explicit optional processing-service client. No Python dependency is required by core.</summary>
    public sealed class HttpDocumentParser : IDisposable
    {
        private readonly HttpClient _client;
        private readonly string _endpoint;
        private readonly string _credentialVariable;
        public HttpDocumentParser(string endpoint, string credentialVariable = null, HttpMessageHandler handler = null)
        {
            if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) ||
                (uri.Scheme != "https" && !(uri.Scheme == "http" && uri.IsLoopback)) ||
                !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
                throw new ArgumentException("Use HTTPS or loopback HTTP with no embedded credentials, query or fragment.");
            _endpoint = endpoint;
            _credentialVariable = credentialVariable;
            _client = handler == null ? new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) : new HttpClient(handler, false);
            _client.Timeout = TimeSpan.FromSeconds(30);
        }

        public async Task<DocumentIngestionResult> IngestFileAsync(string path, string knowledgeBaseId,
            int chunkSize = 400, int overlap = 60, ChunkingStrategy strategy = ChunkingStrategy.FixedSize,
            CancellationToken cancellationToken = default)
        {
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                deadline.CancelAfter(TimeSpan.FromSeconds(30));
                try
                {
                    return await IngestCoreAsync(path, knowledgeBaseId, chunkSize, overlap, strategy, deadline.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    return new DocumentIngestionResult { ErrorMessage = "Document parser exceeded its 30-second deadline." };
                }
            }
        }

        private async Task<DocumentIngestionResult> IngestCoreAsync(string path, string knowledgeBaseId,
            int chunkSize, int overlap, ChunkingStrategy strategy, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var info = new FileInfo(path);
            if (!info.Exists || info.Length > 12 * 1024 * 1024)
                return new DocumentIngestionResult { ErrorMessage = "Document is missing or exceeds the 12 MiB upload limit." };
            byte[] bytes = File.ReadAllBytes(path);
            if (bytes.Length > 12 * 1024 * 1024) throw new InvalidDataException("Document changed beyond upload limit.");
            using (var message = new HttpRequestMessage(HttpMethod.Post, _endpoint))
            {
                if (!string.IsNullOrWhiteSpace(_credentialVariable))
                {
                    string credential = Environment.GetEnvironmentVariable(_credentialVariable);
                    if (string.IsNullOrWhiteSpace(credential))
                        return new DocumentIngestionResult { ErrorMessage = "Document parser credential is not configured." };
                    message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", credential);
                }
                message.Content = new StringContent(new JObject { ["filename"] = info.Name,
                    ["content_base64"] = Convert.ToBase64String(bytes) }.ToString(Formatting.None), Encoding.UTF8, "application/json");
                try
                {
                    using (var response = await _client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false))
                    {
                        if (!response.IsSuccessStatusCode)
                            return new DocumentIngestionResult { ErrorMessage = "Document parser returned HTTP " + (int)response.StatusCode + "." };
                        using (var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                        using (cancellationToken.Register(() => stream.Dispose()))
                        using (var reader = new StreamReader(stream, Encoding.UTF8))
                        {
                            var body = new StringBuilder();
                            var buffer = new char[4096];
                            int count;
                            while ((count = await reader.ReadAsync(buffer, 0, buffer.Length).ConfigureAwait(false)) > 0)
                            {
                                cancellationToken.ThrowIfCancellationRequested();
                                if (body.Length + count > 8 * 1024 * 1024) throw new InvalidDataException();
                                body.Append(buffer, 0, count);
                            }
                            var parsed = JObject.Parse(body.ToString());
                            if (parsed["succeeded"]?.Value<bool>() != true || parsed["text"]?.Type != JTokenType.String)
                                return new DocumentIngestionResult { ErrorMessage = "Document parser returned no extracted text." };
                            return DocumentIngestionService.IngestText(parsed["text"].Value<string>(),
                                Path.GetFileNameWithoutExtension(info.Name), info.Name, knowledgeBaseId, chunkSize, overlap, strategy);
                        }
                    }
                }
                catch (Exception) when (cancellationToken.IsCancellationRequested) { throw new OperationCanceledException(cancellationToken); }
                catch (Exception) { return new DocumentIngestionResult { ErrorMessage = "Document processing failed. Check service configuration and document format." }; }
            }
        }
        public void Dispose() => _client.Dispose();
    }
}
