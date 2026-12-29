using System;
using System.IO;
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
    public sealed class XraiHttpDocumentParserTests
    {
        private sealed class Transport : HttpMessageHandler
        {
            public Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> Send;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) => Send(request, token);
        }

        [Test]
        public async Task ParsedTextProducesGroundedChunksWithSourceIdentity()
        {
            string file = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".docx");
            File.WriteAllBytes(file, new byte[] { 1, 2, 3 });
            try
            {
                var handler = new Transport { Send = async (request, token) =>
                {
                    var payload = JObject.Parse(await request.Content.ReadAsStringAsync());
                    Assert.AreEqual(Path.GetFileName(file), payload["filename"].ToString());
                    CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, Convert.FromBase64String(payload["content_base64"].ToString()));
                    return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"succeeded\":true,\"text\":\"The blue switch controls ventilation.\"}") };
                } };
                using (var parser = new HttpDocumentParser("http://127.0.0.1:8090/ingest/document", handler: handler))
                {
                    var result = await parser.IngestFileAsync(file, "kb-live");
                    Assert.IsTrue(result.Success, result.ErrorMessage);
                    Assert.AreEqual(Path.GetFileNameWithoutExtension(file), result.Chunks[0].DocumentId);
                    Assert.AreEqual("kb-live", result.Chunks[0].Provenance);
                    var retrieved = await new InMemoryKnowledgeProvider(result.Chunks).RetrieveAsync(
                        new KnowledgeQuery { KnowledgeBaseId = "kb-live", QueryText = "ventilation" }, CancellationToken.None);
                    Assert.AreEqual(KnowledgeRetrievalStatus.Succeeded, retrieved.Status);
                }
            }
            finally { File.Delete(file); }
        }

        [TestCase("https://provider.example/ingest?key=private")]
        [TestCase("http://provider.example/ingest")]
        [TestCase("https://user:private@provider.example/ingest")]
        public void UnsafeEndpointRejectedBeforeNetwork(string endpoint)
            => Assert.Throws<ArgumentException>(() => new HttpDocumentParser(endpoint));

        [TestCase(401, "private-provider-error")]
        [TestCase(200, "broken-json-private")]
        [TestCase(200, "{\"succeeded\":true}")]
        public async Task FailureDoesNotLeakProviderPayloadOrProduceChunks(int status, string payload)
        {
            string path = Path.GetTempFileName();
            try
            {
                var handler = new Transport { Send = (request, token) => Task.FromResult(new HttpResponseMessage((HttpStatusCode)status)
                    { Content = new StringContent(payload, Encoding.UTF8, "application/json") }) };
                using (var parser = new HttpDocumentParser("http://127.0.0.1/ingest/document", handler: handler))
                {
                    var result = await parser.IngestFileAsync(path, "kb");
                    Assert.IsFalse(result.Success);
                    Assert.IsEmpty(result.Chunks);
                    StringAssert.DoesNotContain("private", result.ErrorMessage);
                }
            }
            finally { File.Delete(path); }
        }

        [Test]
        public void PreCancelledRequestCannotReadOrUploadDocument()
        {
            using (var cancellation = new CancellationTokenSource())
            using (var parser = new HttpDocumentParser("http://127.0.0.1/ingest/document"))
            {
                cancellation.Cancel();
                Assert.CatchAsync<OperationCanceledException>(async () => await parser.IngestFileAsync("absent", "kb", cancellationToken: cancellation.Token));
            }
        }
    }
}
