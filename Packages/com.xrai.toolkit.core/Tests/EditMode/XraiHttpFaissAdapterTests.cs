using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using XRAI.Toolkit.Runtime.Knowledge;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiHttpFaissAdapterTests
    {
        private sealed class FakeFaissHandler : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                string path = request.RequestUri.AbsolutePath;
                string json = path.EndsWith("/upsert")
                    ? "{\"succeeded\":true,\"inserted\":1}"
                    : "{\"succeeded\":true,\"results\":[{\"DocumentId\":\"c1\",\"ChunkId\":\"c1\",\"Content\":\"Valve V-102\",\"Score\":0.99,\"Source\":\"faiss\"}]}";
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json")
                });
            }
        }

        [Test]
        public async Task HttpFaissVectorAdapter_UpsertAndQuery_Work()
        {
            using (var adapter = new HttpFaissVectorAdapter("http://127.0.0.1:8766", new FakeFaissHandler()))
            {
                await adapter.UpsertAsync("docs", new[]
                {
                    new VectorUpsertRecord { Id = "c1", Content = "Valve V-102", Vector = new[] { 1f, 0f, 0f } }
                });
                var hits = await adapter.QueryAsync("docs", new[] { 0.9f, 0.1f, 0f }, topK: 1);
                Assert.AreEqual(1, hits.Count);
                Assert.AreEqual("c1", hits[0].ChunkId);
                Assert.AreEqual("faiss", hits[0].Source);
            }
        }
    }
}
