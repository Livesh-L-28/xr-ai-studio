using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using XRAI.Toolkit.Runtime.Vision;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiVisionCredentialTests
    {
        [Test]
        public async Task OptInVisionCredentialIsResolvedForEachRequestAndAbsentCredentialFailsClosed()
        {
            string variable = "XRAI_VISION_TEST_" + Guid.NewGuid().ToString("N");
            var handler = new CaptureHandler();
            try
            {
                using (var client = new HttpVisionProviderClient("test", "http://127.0.0.1:8765/vision", handler: handler, tokenEnvVar: variable))
                {
                    var request = new VisionFrameRequest { ImageBytes = new byte[] { 1 }, Task = VisionTaskKind.ObjectDetection };
                    bool rejected = false;
                    try { await client.AnalyzeAsync(request); }
                    catch (InvalidOperationException) { rejected = true; }
                    Assert.IsTrue(rejected);
                    Assert.AreEqual(0, handler.Calls);
                    Environment.SetEnvironmentVariable(variable, "first");
                    await client.AnalyzeAsync(request);
                    Assert.AreEqual("Bearer first", handler.Authorization);
                    Environment.SetEnvironmentVariable(variable, "rotated");
                    await client.AnalyzeAsync(request);
                    Assert.AreEqual("Bearer rotated", handler.Authorization);
                }
            }
            finally { Environment.SetEnvironmentVariable(variable, null); }
        }

        [TestCase("http://example.com/vision")]
        [TestCase("https://user:password@example.com/vision")]
        [TestCase("https://example.com/vision?token=secret")]
        [TestCase("file:///vision")]
        public void InsecureCredentialEndpointsAreRejected(string endpoint)
            => Assert.Throws<ArgumentException>(() => new HttpVisionProviderClient("test", endpoint));

        [Test]
        public async Task VisionRequest_RejectsOversizedImageBeforeNetworkDispatch()
        {
            var handler = new CaptureHandler();
            using (var client = new HttpVisionProviderClient("test", "http://127.0.0.1:8765/vision", handler: handler))
            {
                var result = await client.AnalyzeAsync(new VisionFrameRequest { ImageBytes = new byte[20 * 1024 * 1024 + 1] });
                Assert.IsFalse(result.Succeeded);
                StringAssert.Contains("20 MiB", result.ErrorMessage);
                Assert.AreEqual(0, handler.Calls);
            }
        }

        private sealed class CaptureHandler : HttpMessageHandler
        {
            public int Calls;
            public string Authorization;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                Calls++;
                Authorization = request.Headers.Authorization?.ToString();
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"Succeeded\":true,\"Detections\":[]}") });
            }
        }
    }
}
