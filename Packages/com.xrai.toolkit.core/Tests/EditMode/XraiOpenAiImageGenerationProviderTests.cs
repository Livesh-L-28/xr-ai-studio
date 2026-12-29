using System;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Newtonsoft.Json.Linq;
using XRAI.Toolkit.Runtime.Vision;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiOpenAiImageGenerationProviderTests
    {
        private static readonly byte[] Png = { 0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a, 1, 2, 3 };

        [Test]
        public async Task SendsAuthenticatedGptImageRequestAndReturnsValidatedPng()
        {
            var handler = new CaptureHandler(JsonResponse(Png));
            using (var provider = new OpenAiImageGenerationProvider(handler: handler, apiKeyResolver: () => "test-secret"))
            {
                ImageGenerationResult result = await provider.GenerateAsync(new ImageGenerationRequest
                    { Prompt = "A simple blue cube", Width = 1024, Height = 1024 });
                Assert.IsTrue(result.Succeeded, result.ErrorMessage);
                CollectionAssert.AreEqual(Png, result.ImageBytes);
                Assert.AreEqual("image/png", result.MimeType);
                Assert.AreEqual("Bearer test-secret", handler.Authorization);
                JObject sent = JObject.Parse(handler.Body);
                Assert.AreEqual("gpt-image-2.6-flare", (string)sent["model"]);
                Assert.AreEqual("A simple blue cube", (string)sent["prompt"]);
                Assert.AreEqual("1024x1024", (string)sent["size"]);
                Assert.AreEqual("png", (string)sent["output_format"]);
            }
        }

        [Test]
        public async Task RejectsMissingCredentialsAndUnsupportedDimensionsBeforeNetwork()
        {
            var handler = new CaptureHandler(JsonResponse(Png));
            using (var provider = new OpenAiImageGenerationProvider(handler: handler, apiKeyResolver: () => null))
            {
                ImageGenerationResult noKey = await provider.GenerateAsync(new ImageGenerationRequest { Prompt = "cube" });
                Assert.IsFalse(noKey.Succeeded);
                StringAssert.Contains("credentials", noKey.ErrorMessage);
                ImageGenerationResult badSize = await provider.GenerateAsync(new ImageGenerationRequest { Prompt = "cube", Width = 1000, Height = 1000 });
                Assert.IsFalse(badSize.Succeeded);
                Assert.AreEqual(0, handler.Calls);
            }
        }

        [TestCase("not-json", "invalid JSON")]
        [TestCase("{\"data\":[{}]}", "did not contain")]
        [TestCase("{\"data\":[{\"b64_json\":\"AQID\"}]}", "not a PNG")]
        public async Task RejectsMalformedProviderResponses(string body, string expected)
        {
            var handler = new CaptureHandler(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });
            using (var provider = new OpenAiImageGenerationProvider(handler: handler, apiKeyResolver: () => "test"))
            {
                ImageGenerationResult result = await provider.GenerateAsync(new ImageGenerationRequest { Prompt = "cube" });
                Assert.IsFalse(result.Succeeded);
                StringAssert.Contains(expected, result.ErrorMessage);
            }
        }

        [Test]
        public async Task DoesNotReturnProviderErrorBodyOrAcceptInsecureEndpoint()
        {
            Assert.Throws<ArgumentException>(() => new OpenAiImageGenerationProvider(endpoint: "http://example.test/images"));
            var handler = new CaptureHandler(new HttpResponseMessage(HttpStatusCode.Unauthorized)
                { Content = new StringContent("private provider detail") });
            using (var provider = new OpenAiImageGenerationProvider(handler: handler, apiKeyResolver: () => "test"))
            {
                ImageGenerationResult result = await provider.GenerateAsync(new ImageGenerationRequest { Prompt = "cube" });
                Assert.IsFalse(result.Succeeded);
                StringAssert.Contains("HTTP 401", result.ErrorMessage);
                StringAssert.DoesNotContain("private", result.ErrorMessage);
            }
        }

        private static HttpResponseMessage JsonResponse(byte[] png)
            => new HttpResponseMessage(HttpStatusCode.OK)
                { Content = new StringContent("{\"data\":[{\"b64_json\":\"" + Convert.ToBase64String(png) + "\"}]}", Encoding.UTF8, "application/json") };

        private sealed class CaptureHandler : HttpMessageHandler
        {
            private readonly HttpResponseMessage _response;
            public int Calls;
            public string Authorization;
            public string Body;
            public CaptureHandler(HttpResponseMessage response) { _response = response; }
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                Calls++;
                Authorization = request.Headers.Authorization?.ToString();
                Body = await request.Content.ReadAsStringAsync();
                return _response;
            }
        }
    }
}
