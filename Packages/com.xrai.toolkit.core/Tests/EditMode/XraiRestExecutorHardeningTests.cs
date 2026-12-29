using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using XRAI.Toolkit.Runtime.Providers;
using XRAI.Toolkit.Runtime.Tools;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiRestExecutorHardeningTests
    {
        private sealed class Credentials : ICredentialProvider
        {
            public string Token;
            public string GetBearerToken() => Token;
        }
        private sealed class CaptureHandler : HttpMessageHandler
        {
            public int Calls;
            public string Authorization;
            public string Method;
            public string Body;
            public HttpStatusCode Status = HttpStatusCode.OK;
            public string Response = "{\"status\":\"ok\"}";
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Calls++;
                Authorization = request.Headers.Authorization?.Parameter;
                Method = request.Method.Method;
                Body = request.Content == null ? null : await request.Content.ReadAsStringAsync();
                return new HttpResponseMessage(Status) { Content = new StringContent(Response) };
            }
        }
        [Test]
        public async Task AuthorizedGetUsesCredentialAndReadsRealResponse()
        {
            var handler = new CaptureHandler(); var credentials = new Credentials { Token = "ephemeral-test-token" };
            using (var tool = new RestAndWebhookExecutor("health", "Health", "http://127.0.0.1:8765/health", "GET", handler: handler, credentialProvider: credentials))
            {
                var result = await tool.ExecuteAsync(new Dictionary<string,string> { ["ignored"] = "x" }, false, CancellationToken.None);
                Assert.IsTrue(result.Succeeded); Assert.AreEqual("GET", handler.Method); Assert.IsNull(handler.Body);
                Assert.AreEqual("ephemeral-test-token", handler.Authorization); StringAssert.Contains("status", result.Output);
            }
        }
        [Test]
        public async Task DryRunDoesNotReadCredentialOrSendAndMissingCredentialFailsClosed()
        {
            var handler = new CaptureHandler(); var credentials = new Credentials();
            using (var tool = new RestAndWebhookExecutor("health", "Health", "http://127.0.0.1/health", "GET", handler: handler, credentialProvider: credentials))
            {
                var dry = await tool.ExecuteAsync(null, true, CancellationToken.None);
                Assert.IsTrue(dry.Succeeded); Assert.IsTrue(dry.DryRun); Assert.AreEqual(0, handler.Calls);
                var rejected = await tool.ExecuteAsync(null, false, CancellationToken.None);
                Assert.IsTrue(rejected.Rejected); Assert.AreEqual(0, handler.Calls);
            }
        }
        [Test]
        public void RemoteHttpAndCredentialEmbeddedUrlAreRejected()
        {
            Assert.Throws<ArgumentException>(() => new RestAndWebhookExecutor("x", "X", "http://example.com/path"));
            Assert.Throws<ArgumentException>(() => new RestAndWebhookExecutor("x", "X", "https://user:pass@example.com/path"));
        }
        [Test]
        public void PreCancelledRequestDoesNotReachHandler()
        {
            var handler = new CaptureHandler(); var credentials = new Credentials { Token = "test" };
            using (var tool = new RestAndWebhookExecutor("health", "Health", "http://127.0.0.1/health", "GET", handler: handler, credentialProvider: credentials))
            using (var cancelled = new CancellationTokenSource())
            {
                cancelled.Cancel();
                Assert.CatchAsync<OperationCanceledException>(async () => await tool.ExecuteAsync(null, false, cancelled.Token));
                Assert.AreEqual(0, handler.Calls);
            }
        }
        [Test]
        public void OversizedResponseIsRejected()
        {
            var handler = new CaptureHandler { Response = new string('x', 1048577) };
            using (var tool = new RestAndWebhookExecutor("health", "Health", "http://127.0.0.1/health", "GET", handler: handler))
                Assert.ThrowsAsync<System.IO.InvalidDataException>(async () => await tool.ExecuteAsync(null, false, CancellationToken.None));
        }
    }
}
