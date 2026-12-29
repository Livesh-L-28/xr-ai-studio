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
    public sealed class XraiExternalVectorProviderTests
    {
        private sealed class FixedEmbedding : IEmbeddingProvider
        {
            public string ProviderName => "controlled-test";
            public Task<float[]> EmbedAsync(string text, CancellationToken cancellationToken = default) =>
                Task.FromResult(new[] { 1f, 0f, 0f });
        }

        private sealed class Handler : HttpMessageHandler
        {
            public bool Fail;
            public JObject LastBody;
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                LastBody = JObject.Parse(await request.Content.ReadAsStringAsync());
                string body = Fail ? "{\"succeeded\":false,\"error\":\"rejected\"}" :
                    request.RequestUri.AbsolutePath.EndsWith("/query") ?
                    "{\"succeeded\":true,\"results\":[{\"DocumentId\":\"manual\",\"ChunkId\":\"c1\",\"Content\":\"test evidence\",\"Score\":0.9,\"Source\":\"qdrant\",\"Metadata\":{\"source_title\":\"Manual\",\"page_label\":\"2\"}}]}" :
                    "{\"succeeded\":true,\"inserted\":1}";
                return new HttpResponseMessage(HttpStatusCode.OK)
                { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            }
        }

        [Test]
        public async Task ExternalProvider_IndexesExplicitlyAndPreservesEvidence()
        {
            var handler = new Handler();
            using (var adapter = new HttpFaissVectorAdapter("http://127.0.0.1:8766", handler, backend: "qdrant"))
            {
                var provider = new ExternalVectorKnowledgeProvider(adapter, new FixedEmbedding(), 0.5f);
                int count = await provider.IndexChunksAsync("docs", new[] {
                    new KnowledgeEvidence { DocumentId = "manual", ChunkId = "c1", SourceTitle = "Manual", Content = "test evidence" }
                });
                Assert.AreEqual(1, count);
                Assert.AreEqual("qdrant", (string)handler.LastBody["expected_backend"]);
                Assert.AreEqual("manual", (string)handler.LastBody["records"][0]["metadata"]["document_id"]);
                var result = await provider.RetrieveAsync(new KnowledgeQuery { KnowledgeBaseId = "docs", QueryText = "question" }, CancellationToken.None);
                Assert.AreEqual(KnowledgeRetrievalStatus.Succeeded, result.Status);
                Assert.AreEqual("Manual", result.Evidence[0].SourceTitle);
                Assert.AreEqual("2", result.Evidence[0].PageLabel);
                Assert.ThrowsAsync<InvalidOperationException>(async () => await provider.RetrieveAsync(
                    new KnowledgeQuery { KnowledgeBaseId = "docs", QueryText = "question", Filters = new Dictionary<string, string> { ["role"] = "operator" } }, CancellationToken.None));
                handler.Fail = true;
                Assert.ThrowsAsync<InvalidOperationException>(async () => await adapter.QueryAsync("docs", new[] { 1f, 0f, 0f }, 3));
            }
        }
    }
}
