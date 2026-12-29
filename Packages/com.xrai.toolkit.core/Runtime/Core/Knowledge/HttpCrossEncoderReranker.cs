using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using XRAI.Toolkit.Runtime.Providers;

namespace XRAI.Toolkit.Runtime.Knowledge
{
    public interface IKnowledgeReranker
    {
        Task<IReadOnlyList<KnowledgeEvidence>> RerankAsync(string query, IReadOnlyList<KnowledgeEvidence> candidates, int topK, CancellationToken cancellationToken);
    }

    /// <summary>Optional authenticated ONNX cross-encoder service; errors never become lexical fallback.</summary>
    public sealed class HttpCrossEncoderReranker : IKnowledgeReranker
    {
        private static readonly HttpClient Shared = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
        private readonly HttpClient _client;
        private readonly Uri _endpoint;
        private readonly ICredentialProvider _credentials;
        private readonly TimeSpan _timeout;

        public HttpCrossEncoderReranker(string endpoint, ICredentialProvider credentials, float timeoutSeconds = 15, HttpClient client = null)
        {
            if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) || (uri.Scheme != "http" && uri.Scheme != "https") || !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
                throw new ArgumentException("A credential-free HTTP(S) reranking base URL is required.", nameof(endpoint));
            if (uri.Scheme == "http" && !uri.IsLoopback) throw new ArgumentException("Remote reranking requires HTTPS.", nameof(endpoint));
            if (float.IsNaN(timeoutSeconds) || timeoutSeconds <= 0 || timeoutSeconds > 30) throw new ArgumentOutOfRangeException(nameof(timeoutSeconds));
            _endpoint = new Uri(endpoint.TrimEnd('/') + "/rerank");
            _credentials = credentials ?? throw new ArgumentNullException(nameof(credentials));
            _timeout = TimeSpan.FromSeconds(timeoutSeconds);
            _client = client ?? Shared;
        }

        public async Task<IReadOnlyList<KnowledgeEvidence>> RerankAsync(string query, IReadOnlyList<KnowledgeEvidence> candidates, int topK, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(query) || query.Length > 2048) throw new ArgumentException("Query must contain 1–2048 characters.", nameof(query));
            if (candidates == null || candidates.Count > 32) throw new ArgumentException("Rerank at most 32 candidates.", nameof(candidates));
            if (topK < 1 || topK > 32) throw new ArgumentOutOfRangeException(nameof(topK));
            if (candidates.Count == 0) return Array.Empty<KnowledgeEvidence>();
            int characters = query.Length;
            var documents = new JArray();
            for (int index = 0; index < candidates.Count; index++)
            {
                var item = candidates[index];
                if (item == null || string.IsNullOrWhiteSpace(item.Content) || item.Content.Length > 8192) throw new ArgumentException("Each candidate must contain 1–8192 characters.", nameof(candidates));
                characters += item.Content.Length;
                documents.Add(new JObject { ["id"] = index.ToString(System.Globalization.CultureInfo.InvariantCulture), ["text"] = item.Content });
            }
            if (characters > 131072) throw new ArgumentException("Combined reranking input exceeds 131072 characters.");
            string token = _credentials.GetBearerToken();
            if (string.IsNullOrWhiteSpace(token)) throw new InvalidOperationException("Reranker credential environment variable is unavailable.");
            using (var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            using (var request = new HttpRequestMessage(HttpMethod.Post, _endpoint))
            {
                linked.CancelAfter(_timeout);
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
                request.Content = new StringContent(new JObject { ["query"] = query, ["documents"] = documents,
                    ["top_k"] = Math.Min(topK, candidates.Count), ["timeout_ms"] = (int)_timeout.TotalMilliseconds }.ToString(Formatting.None), Encoding.UTF8, "application/json");
                using (var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, linked.Token).ConfigureAwait(false))
                {
                    if (!response.IsSuccessStatusCode) throw new InvalidOperationException("Cross-encoder reranking failed with HTTP " + (int)response.StatusCode + ".");
                    using (var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    using (var output = new MemoryStream())
                    {
                        byte[] buffer = new byte[4096];
                        int size;
                        while ((size = await stream.ReadAsync(buffer, 0, buffer.Length, linked.Token).ConfigureAwait(false)) > 0)
                        {
                            if (output.Length + size > 131072) throw new InvalidDataException("Reranking response exceeds allowed size.");
                            output.Write(buffer, 0, size);
                        }
                        linked.Token.ThrowIfCancellationRequested();
                        var body = JObject.Parse(Encoding.UTF8.GetString(output.ToArray()));
                        if (body["succeeded"]?.Value<bool>() != true || body["score_kind"]?.Value<string>() != "cross_encoder_raw_logit") throw new InvalidDataException("Unexpected reranking response contract.");
                        var ranks = body["results"] as JArray;
                        if (ranks == null || ranks.Count != Math.Min(topK, candidates.Count)) throw new InvalidDataException("Reranker returned incomplete results.");
                        var seen = new HashSet<int>();
                        var result = new List<KnowledgeEvidence>();
                        double previous = double.PositiveInfinity;
                        foreach (var rank in ranks)
                        {
                            int index = rank["index"]?.Value<int>() ?? -1;
                            double score = rank["score"]?.Value<double>() ?? double.NaN;
                            if (index < 0 || index >= candidates.Count || rank["id"]?.Value<string>() != index.ToString(System.Globalization.CultureInfo.InvariantCulture)
                                || !seen.Add(index) || double.IsNaN(score) || double.IsInfinity(score) || score > previous)
                                throw new InvalidDataException("Reranker returned invalid identities, ordering or scores.");
                            previous = score;
                            var source = candidates[index];
                            result.Add(new KnowledgeEvidence { DocumentId = source.DocumentId, ChunkId = source.ChunkId,
                                Content = source.Content, SourceTitle = source.SourceTitle, PageLabel = source.PageLabel,
                                Provenance = source.Provenance, RelevanceScore = source.RelevanceScore });
                        }
                        return result;
                    }
                }
            }
        }
    }
}
