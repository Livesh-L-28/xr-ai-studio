using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace XRAI.Toolkit.Runtime.Knowledge
{
    /// <summary>
    /// Real HTTP client implementing IVectorDatabaseAdapter against Services/xrai_faiss_service.py (B06).
    /// </summary>
    public sealed class HttpFaissVectorAdapter : IVectorDatabaseAdapter, IDisposable
    {
        private readonly HttpClient _http;
        private readonly string _baseUrl;

        public string AdapterName => "faiss_http";

        public HttpFaissVectorAdapter(string baseUrl = "http://127.0.0.1:8766", HttpMessageHandler handler = null, TimeSpan? timeout = null)
        {
            if (string.IsNullOrWhiteSpace(baseUrl))
                throw new ArgumentException("FAISS service base URL is required.");
            _baseUrl = baseUrl.TrimEnd('/');
            _http = handler != null ? new HttpClient(handler, disposeHandler: false) : new HttpClient();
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
            using (var content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json"))
            using (var resp = await _http.PostAsync($"{_baseUrl}/vectors/upsert", content, cancellationToken).ConfigureAwait(false))
            {
                resp.EnsureSuccessStatusCode();
            }
        }

        public async Task<IReadOnlyList<RankedEvidenceItem>> QueryAsync(string collection, float[] queryVector, int topK, CancellationToken cancellationToken = default)
        {
            var body = new JObject
            {
                ["collection"] = collection ?? "default",
                ["query_vector"] = new JArray(queryVector ?? Array.Empty<float>()),
                ["top_k"] = Math.Max(1, topK)
            };
            using (var content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json"))
            using (var resp = await _http.PostAsync($"{_baseUrl}/vectors/query", content, cancellationToken).ConfigureAwait(false))
            {
                resp.EnsureSuccessStatusCode();
                string json = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                var obj = JObject.Parse(json);
                var results = obj["results"]?.ToObject<List<RankedEvidenceItem>>();
                return results ?? new List<RankedEvidenceItem>();
            }
        }

        public void Dispose() => _http?.Dispose();
    }
}
