using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace XRAI.Toolkit.Runtime.Knowledge
{
    /// <summary>
    /// HTTP vector adapter for the provider-neutral XRAI vector service (backward-compatible FAISS constructor).
    /// </summary>
    public sealed class HttpFaissVectorAdapter : IVectorDatabaseAdapter, IDisposable
    {
        private readonly HttpClient _http;
        private readonly string _baseUrl;

        private readonly string _tokenEnvVar;
        private readonly string _backend;
        public string AdapterName { get; }

        public HttpFaissVectorAdapter(string baseUrl = "http://127.0.0.1:8766", HttpMessageHandler handler = null, TimeSpan? timeout = null, string backend = "faiss", string tokenEnvVar = "")
        {
            if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
                !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
                throw new ArgumentException("A valid HTTP(S) vector service base URL without embedded credentials is required.");
            if (backend != "faiss" && backend != "chroma" && backend != "qdrant" && backend != "pgvector")
                throw new ArgumentException("Unsupported vector backend.");
            _backend = backend;
            AdapterName = backend + "_http";
            _tokenEnvVar = tokenEnvVar;
            _baseUrl = baseUrl.TrimEnd('/');
            _http = handler != null ? new HttpClient(handler, disposeHandler: false) : new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
            _http.Timeout = timeout ?? TimeSpan.FromSeconds(20);
        }

        public async Task UpsertAsync(string collection, IReadOnlyList<VectorUpsertRecord> records, CancellationToken cancellationToken = default)
        {
            var arr = new JArray();
            if (records != null)
            {
                foreach (var r in records)
                {
                    arr.Add(new JObject
                    {
                        ["id"] = r.Id,
                        ["content"] = r.Content,
                        ["vector"] = new JArray(r.Vector ?? Array.Empty<float>()),
                        ["metadata"] = JObject.FromObject(r.Metadata ?? new Dictionary<string, string>())
                    });
                }
            }
            var body = new JObject { ["collection"] = collection ?? "default", ["records"] = arr };
            await PostAsync("upsert", body, cancellationToken).ConfigureAwait(false);
        }

        public async Task<IReadOnlyList<RankedEvidenceItem>> QueryAsync(string collection, float[] queryVector, int topK, CancellationToken cancellationToken = default)
        {
            var body = new JObject
            {
                ["collection"] = collection ?? "default",
                ["query_vector"] = new JArray(queryVector ?? Array.Empty<float>()),
                ["top_k"] = Math.Max(1, topK)
            };
            var obj = await PostAsync("query", body, cancellationToken).ConfigureAwait(false);
            var results = obj["results"]?.ToObject<List<RankedEvidenceItem>>();
            if (results == null) throw new InvalidOperationException("Vector service returned no results array.");
            foreach (var item in results)
                if (item == null || !string.Equals(item.Source, _backend, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Vector service returned an unexpected backend identity.");
            return results;
        }

        private async Task<JObject> PostAsync(string operation, JObject body, CancellationToken cancellationToken)
        {
            body["expected_backend"] = _backend;
            using (var request = new HttpRequestMessage(HttpMethod.Post, $"{_baseUrl}/vectors/{operation}"))
            {
                request.Content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json");
                string token = string.IsNullOrWhiteSpace(_tokenEnvVar) ? null : Environment.GetEnvironmentVariable(_tokenEnvVar);
                if (!string.IsNullOrWhiteSpace(_tokenEnvVar) && string.IsNullOrWhiteSpace(token))
                    throw new InvalidOperationException("Configured vector service token environment variable is missing.");
                if (!string.IsNullOrWhiteSpace(token))
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                using (var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false))
                {
                    response.EnsureSuccessStatusCode();
                    var obj = JObject.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
                    if (obj["succeeded"]?.Value<bool>() != true)
                        throw new InvalidOperationException("Vector backend reported a failed operation.");
                    return obj;
                }
            }
        }

        public void Dispose() => _http?.Dispose();
    }
}
