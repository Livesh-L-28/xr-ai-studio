using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Tools;
using XRAI.Toolkit.Runtime.Vision;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiVisionRagRestTests
    {
        private sealed class StaticJsonHandler : HttpMessageHandler
        {
            private readonly string _json;
            public StaticJsonHandler(string json) { _json = json; }
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
                Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(_json, Encoding.UTF8, "application/json")
                });
        }

        [Test]
        public async Task HttpVisionClient_AppliesSpatialGroundingLabelMap()
        {
            var map = new SpatialGroundingLabelMap();
            map.BindLabel("pump", "scene_pump_01");
            string json = "{\"Succeeded\":true,\"SummaryText\":\"Found pump\",\"Detections\":[{\"Label\":\"pump\",\"Confidence\":0.91}]}";
            using (var client = new HttpVisionProviderClient("yolo_http", "http://127.0.0.1:8090/vision", map, new StaticJsonHandler(json)))
            {
                var res = await client.AnalyzeAsync(new VisionFrameRequest { ImageBytes = new byte[] { 1, 2, 3 }, Task = VisionTaskKind.ObjectDetection });
                Assert.IsTrue(res.Succeeded);
                Assert.AreEqual("scene_pump_01", res.Detections[0].MappedSceneEntityId);
            }
        }

        [Test]
        public void QueryTransformAndRerank_PromotesMatchingEvidenceAndCompresses()
        {
            var candidates = new List<RankedEvidenceItem>
            {
                new RankedEvidenceItem { DocumentId = "d1", ChunkId = "c1", Content = "Unrelated text about lighting.", Score = 0.6 },
                new RankedEvidenceItem { DocumentId = "d1", ChunkId = "c2", Content = "Valve V-102 must remain closed during flushing.", Score = 0.5 }
            };
            var reranked = QueryTransformAndRerankService.RerankByTermOverlap("Valve V-102 flushing", candidates, topK: 2);
            Assert.AreEqual("c2", reranked[0].ChunkId);
            string compressed = QueryTransformAndRerankService.CompressContext(reranked, maxChars: 60);
            Assert.LessOrEqual(compressed.Length, 60);
        }

        [Test]
        public async Task RestAndWebhookExecutor_SupportsDryRunAndLiveCall()
        {
            using (var exec = new RestAndWebhookExecutor("hook_1", "Test Hook", "http://127.0.0.1:8080/hook", "POST", isWebhook: true, handler: new StaticJsonHandler("{\"ok\":true}")))
            {
                var dry = await exec.ExecuteAsync(new Dictionary<string, string> { { "k", "v" } }, dryRun: true, CancellationToken.None);
                Assert.IsTrue(dry.Succeeded);
                Assert.IsTrue(dry.DryRun);
                Assert.IsTrue(dry.Output.Contains("DRY_RUN POST"));

                var live = await exec.ExecuteAsync(new Dictionary<string, string> { { "k", "v" } }, dryRun: false, CancellationToken.None);
                Assert.IsTrue(live.Succeeded);
                Assert.AreEqual("{\"ok\":true}", live.Output);
            }
        }
    }
}
