using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using XRAI.Toolkit.Runtime.Knowledge;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiManagedVectorAdapterTests
    {
        private sealed class Embedding : IEmbeddingProvider
        {
            public string ProviderName => "unit-test";
            public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(new[] { 1f, 0f });
        }

        private sealed class Handler : HttpMessageHandler
        {
            public JObject Body;
            public string Path;
            public string Role = "operator";
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            {
                Path = request.RequestUri.AbsolutePath;
                Body = JObject.Parse(await request.Content.ReadAsStringAsync());
                var response = new JObject { ["succeeded"] = true };
                if (Path.EndsWith("delete-document")) response["deleted"] = 2;
                else if (Path.EndsWith("delete-collection")) response["deleted"] = true;
                else response["results"] = new JArray(new JObject {
                    ["DocumentId"] = "manual", ["ChunkId"] = "c1", ["Content"] = "approved evidence",
                    ["Score"] = 0.9, ["Source"] = "faiss", ["Metadata"] = new JObject { ["role"] = Role }
                });
                return new HttpResponseMessage(HttpStatusCode.OK) {
                    Content = new StringContent(response.ToString(), Encoding.UTF8, "application/json")
                };
            }
        }

        [Test]
        public async Task FilteredRetrievalSendsFiltersAndRejectsEvidenceOutsideFilter()
        {
            var handler = new Handler();
            using (var adapter = new HttpFaissVectorAdapter(handler: handler))
            {
                var provider = new ExternalVectorKnowledgeProvider(adapter, new Embedding());
                var query = new KnowledgeQuery { KnowledgeBaseId = "docs", QueryText = "question",
                    Filters = new Dictionary<string, string> { ["role"] = "operator" } };
                var result = await provider.RetrieveAsync(query, CancellationToken.None);
                Assert.AreEqual(KnowledgeRetrievalStatus.Succeeded, result.Status);
                Assert.AreEqual("operator", (string)handler.Body["filters"]["role"]);
                Assert.AreEqual("faiss", (string)handler.Body["expected_backend"]);
                handler.Role = "admin";
                Assert.ThrowsAsync<InvalidOperationException>(async () => await provider.RetrieveAsync(query, CancellationToken.None));
            }
        }

        [Test]
        public async Task LifecycleOperationsSendCollectionDocumentAndBackend()
        {
            var handler = new Handler();
            using (var adapter = new HttpFaissVectorAdapter(handler: handler))
            {
                Assert.AreEqual(2, await adapter.DeleteDocumentAsync("docs", "manual"));
                Assert.AreEqual("/vectors/delete-document", handler.Path);
                Assert.AreEqual("manual", (string)handler.Body["document_id"]);
                Assert.AreEqual("docs", (string)handler.Body["collection"]);
                Assert.IsTrue(await adapter.DeleteCollectionAsync("docs"));
                Assert.AreEqual("/vectors/delete-collection", handler.Path);
                Assert.ThrowsAsync<ArgumentException>(async () => await adapter.DeleteCollectionAsync(""));
                Assert.ThrowsAsync<ArgumentException>(async () => await adapter.DeleteDocumentAsync("docs", ""));
            }
        }
    }
}
