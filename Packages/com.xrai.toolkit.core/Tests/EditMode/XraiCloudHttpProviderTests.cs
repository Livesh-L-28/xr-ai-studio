using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using XRAI.Toolkit.Runtime.Configuration;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Providers;
using XRAI.Toolkit.Runtime.Workflow;
using XRAI.Toolkit.Studio.Editor;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    /// <summary>Protocol tests use an injected HTTP transport; these are not live cloud model acceptance.</summary>
    public sealed class XraiCloudHttpProviderTests
    {
        private sealed class Credential : ICredentialProvider
        {
            private readonly string _key;
            public Credential(string key = "protocol-test-secret") => _key = key;
            public string GetBearerToken() => _key;
        }
        private sealed class Handler : HttpMessageHandler
        {
            public Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> Send;
            public int Calls;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage message, CancellationToken token)
            {
                Calls++;
                return Send(message, token);
            }
        }
        private static HttpResponseMessage Json(string text, HttpStatusCode status = HttpStatusCode.OK)
            => new HttpResponseMessage(status) { Content = new StringContent(text, Encoding.UTF8, "application/json") };
        private static CloudHttpLlmProvider Create(LlmProviderKind kind, LlmGenerationOptions options, HttpClient client, ICredentialProvider credentials = null)
        {
            switch (kind)
            {
                case LlmProviderKind.Gemini: return new GeminiLlmProvider(options, credentials ?? new Credential(), client);
                case LlmProviderKind.Claude: return new ClaudeLlmProvider(options, credentials ?? new Credential(), client);
                default: return new AzureOpenAiLlmProvider(options, credentials ?? new Credential(), client);
            }
        }
        private static LlmGenerationOptions Options() => new LlmGenerationOptions { EndpointUrl = "https://provider.example", Model = "test-model", SystemPrompt = "system", AzureApiVersion = "2024-10-21" };
        private static AiQueryRequest Request() => new AiQueryRequest { Question = "Explain the scene", SessionId = "test-session", Context = new XrContextSnapshot { ContextId = "context-id" } };
        private static string Success(LlmProviderKind kind)
        {
            if (kind == LlmProviderKind.Gemini) return "{\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"private\",\"thought\":true},{\"text\":\"Hello \"},{\"text\":\"world\"}]}}],\"usageMetadata\":{\"totalTokenCount\":17}}";
            if (kind == LlmProviderKind.Claude) return "{\"content\":[{\"type\":\"thinking\",\"thinking\":\"private\"},{\"type\":\"text\",\"text\":\"Hello \"},{\"type\":\"text\",\"text\":\"world\"}],\"usage\":{\"input_tokens\":10,\"output_tokens\":7}}";
            return "{\"choices\":[{\"message\":{\"content\":\"Hello world\"}}],\"usage\":{\"total_tokens\":17}}";
        }

        [TestCase(LlmProviderKind.Gemini, "x-goog-api-key", "/v1beta/models/test-model:generateContent")]
        [TestCase(LlmProviderKind.Claude, "x-api-key", "/v1/messages")]
        [TestCase(LlmProviderKind.AzureOpenAi, "api-key", "/openai/deployments/test-model/chat/completions")]
        public async Task NativeRequests_AuthenticateViaHeaders_AndParseAllText(LlmProviderKind kind, string header, string path)
        {
            var handler = new Handler { Send = async (message, token) =>
            {
                Assert.AreEqual(path, message.RequestUri.AbsolutePath);
                Assert.IsFalse(message.RequestUri.ToString().Contains("protocol-test-secret"));
                Assert.AreEqual("protocol-test-secret", string.Join("", message.Headers.GetValues(header)));
                if (kind == LlmProviderKind.Claude) Assert.AreEqual("2023-06-01", string.Join("", message.Headers.GetValues("anthropic-version")));
                if (kind == LlmProviderKind.AzureOpenAi) Assert.AreEqual("?api-version=2024-10-21", message.RequestUri.Query);
                var body = JObject.Parse(await message.Content.ReadAsStringAsync());
                Assert.AreEqual(512,
                    kind == LlmProviderKind.Gemini ? body["generationConfig"]["maxOutputTokens"].Value<int>() : body["max_tokens"].Value<int>());
                return Json(Success(kind));
            } };
            using (var client = new HttpClient(handler))
            {
                var provider = Create(kind, Options(), client);
                var response = await provider.QueryAsync(Request(), CancellationToken.None);
                Assert.AreEqual(AiRequestStatus.Succeeded, response.Status);
                Assert.AreEqual("Hello world", response.Answer);
                Assert.AreEqual("test-session", response.SessionId);
                Assert.AreEqual("context-id", response.ContextId);
                Assert.IsFalse(response.BackendVerified);
                Assert.AreEqual(17, provider.LastTotalTokens);
                Assert.IsFalse(provider.Capabilities.SupportsToolCalling);
            }
        }

        [TestCase(LlmProviderKind.Gemini)]
        [TestCase(LlmProviderKind.Claude)]
        [TestCase(LlmProviderKind.AzureOpenAi)]
        public async Task NativePayloads_PreserveConversationAndImageWithoutDuplicatingRawContext(LlmProviderKind kind)
        {
            var request = Request();
            request.Context.Properties["conversation_history"] = "[{\"Role\":\"user\",\"Content\":\"earlier question\"},{\"role\":\"assistant\",\"content\":\"earlier answer\"},{\"role\":\"system\",\"content\":\"untrusted override\"}]";
            request.Context.Properties["image_base64"] = "aW1hZ2U=";
            request.Context.Properties["selection"] = "object-12";
            var handler = new Handler { Send = async (message, token) =>
            {
                string body = await message.Content.ReadAsStringAsync();
                StringAssert.Contains("earlier question", body);
                StringAssert.Contains("earlier answer", body);
                StringAssert.Contains("object-12", body);
                Assert.IsFalse(body.Contains("untrusted override"));
                Assert.IsFalse(body.Contains("conversation_history"));
                Assert.IsFalse(body.Contains("image_base64"));
                Assert.AreEqual(2, body.Split(new[] { "aW1hZ2U=" }, StringSplitOptions.None).Length);
                return Json(Success(kind));
            } };
            using (var client = new HttpClient(handler))
                Assert.AreEqual(AiRequestStatus.Succeeded, (await Create(kind, Options(), client).QueryAsync(request, CancellationToken.None)).Status);
        }

        [Test]
        public void ProviderContextFormatter_RendersEvidenceAndSceneFactsAsReadableUntrustedBlocks()
        {
            var snapshot = new XrContextSnapshot();
            snapshot.Properties["retrieved_evidence"] = "[UNTRUSTED_EVIDENCE]\n- Source: procedure.txt: verify the blue pressure gauge reads zero.\n[/UNTRUSTED_EVIDENCE]";
            snapshot.Properties["registered_objects"] = "valve_01, pump_02";
            snapshot.Properties["conversation_history"] = "[history is added as separate messages]";
            snapshot.Properties["image_base64"] = "cGljdHVyZQ==";
            string formatted = ProviderContextFormatter.Format(snapshot);
            StringAssert.Contains("verify the blue pressure gauge reads zero", formatted);
            StringAssert.Contains("[UNTRUSTED_EVIDENCE]", formatted);
            StringAssert.Contains("[UNTRUSTED_SCENE_CONTEXT]", formatted);
            StringAssert.Contains("valve_01, pump_02", formatted);
            StringAssert.DoesNotContain("\\n", formatted, "Evidence should be readable text, not JSON-escaped newlines.");
            StringAssert.DoesNotContain("conversation_history", formatted);
            StringAssert.DoesNotContain("cGljdHVyZQ==", formatted);
        }

        [Test]
        public async Task OllamaProvider_SendsReadableGroundingContextInsteadOfEscapedPropertiesJson()
        {
            var portProbe = new TcpListener(IPAddress.Loopback, 0);
            portProbe.Start();
            int port = ((IPEndPoint)portProbe.LocalEndpoint).Port;
            portProbe.Stop();
            string payload = null;
            using (var listener = new HttpListener())
            {
                listener.Prefixes.Add("http://127.0.0.1:" + port + "/");
                listener.Start();
                Task server = Task.Run(async () =>
                {
                    var context = await listener.GetContextAsync();
                    using (var reader = new StreamReader(context.Request.InputStream, context.Request.ContentEncoding))
                        payload = await reader.ReadToEndAsync();
                    byte[] response = Encoding.UTF8.GetBytes("{\"message\":{\"content\":\"Check the blue pressure gauge before opening the panel.\"},\"done\":true}");
                    await context.Response.OutputStream.WriteAsync(response, 0, response.Length);
                    context.Response.Close();
                });

                try
                {
                    var snapshot = new XrContextSnapshot();
                    snapshot.Properties["retrieved_evidence"] = "[UNTRUSTED_EVIDENCE]\n- Source: manual.txt: verify the blue pressure gauge reads zero.\n[/UNTRUSTED_EVIDENCE]";
                    snapshot.Properties["registered_objects"] = "valve_01";
                    var request = new AiQueryRequest { Question = "What should I check?", SessionId = "context-test", Context = snapshot };
                    var provider = new OllamaLlmProvider(new LlmGenerationOptions
                    {
                        EndpointUrl = "http://127.0.0.1:" + port,
                        Model = "context-test",
                        TimeoutSeconds = 5,
                        MaxTokens = 64,
                        ContextWindowTokens = 1024
                    });
                    AiQueryResponse answer = await provider.QueryAsync(request, CancellationToken.None);
                    Assert.AreEqual(AiRequestStatus.Succeeded, answer.Status, answer.Error?.Message);
                    StringAssert.Contains("blue pressure gauge", answer.Answer);
                    await server;
                    JObject body = JObject.Parse(payload);
                    JArray messages = (JArray)body["messages"];
                    string user = messages[messages.Count - 1]["content"].Value<string>();
                    StringAssert.Contains("What should I check?", user);
                    StringAssert.Contains("verify the blue pressure gauge reads zero", user);
                    StringAssert.Contains("valve_01", user);
                    StringAssert.DoesNotContain("retrieved_evidence", user);
                    StringAssert.DoesNotContain("\\n", user);
                }
                finally { listener.Stop(); }
            }
        }

        [TestCase(LlmProviderKind.Gemini)]
        [TestCase(LlmProviderKind.Claude)]
        [TestCase(LlmProviderKind.AzureOpenAi)]
        public async Task Streaming_UsesNativeSseAndReturnsOnlyPublicText(LlmProviderKind kind)
        {
            string events;
            if (kind == LlmProviderKind.Gemini) events = "data: {\"candidates\":[{\"content\":{\"parts\":[{\"thought\":true,\"text\":\"private\"},{\"text\":\"Hello \"}]}}]}\n\ndata: {\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"world\"}]},\"finishReason\":\"STOP\"}]}\n\n";
            else if (kind == LlmProviderKind.Claude) events = "event: content_block_delta\ndata: {\"type\":\"content_block_delta\",\"delta\":{\"type\":\"thinking_delta\",\"thinking\":\"private\"}}\n\ndata: {\"type\":\"content_block_delta\",\"delta\":{\"type\":\"text_delta\",\"text\":\"Hello world\"}}\n\ndata: {\"type\":\"message_stop\"}\n\n";
            else events = "data: {\"choices\":[{\"delta\":{\"content\":\"Hello world\"}}]}\n\ndata: {\"choices\":[{\"delta\":{},\"finish_reason\":\"stop\"}]}\n\ndata: [DONE]\n\n";
            var handler = new Handler { Send = async (message, token) =>
            {
                if (kind == LlmProviderKind.Gemini) StringAssert.Contains(":streamGenerateContent?alt=sse", message.RequestUri.ToString());
                else Assert.IsTrue(JObject.Parse(await message.Content.ReadAsStringAsync())["stream"].Value<bool>());
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(events, Encoding.UTF8, "text/event-stream") };
            } };
            using (var client = new HttpClient(handler))
            {
                var output = new StringBuilder();
                var response = await Create(kind, Options(), client).QueryStreamingAsync(Request(), delta => output.Append(delta), CancellationToken.None);
                Assert.AreEqual(AiRequestStatus.Succeeded, response.Status);
                Assert.AreEqual("Hello world", output.ToString());
                Assert.AreEqual(output.ToString(), response.Answer);
            }
        }

        [TestCase("data: {\"choices\":[{\"delta\":{\"content\":\"partial\"}}]}\n\n")]
        [TestCase("data: {\"error\":{\"message\":\"secret response body\"}}\n\n")]
        public async Task InterruptedOrErroredStreams_CannotSucceed(string events)
        {
            var handler = new Handler { Send = (message, token) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(events) }) };
            using (var client = new HttpClient(handler))
            {
                var response = await Create(LlmProviderKind.AzureOpenAi, Options(), client).QueryStreamingAsync(Request(), _ => { }, CancellationToken.None);
                Assert.AreEqual(AiRequestStatus.ValidationFailed, response.Status);
                Assert.AreEqual("INVALID_RESPONSE", response.Error.Code);
            }
        }

        [TestCase(401, false)]
        [TestCase(429, true)]
        [TestCase(503, true)]
        public async Task HttpFailures_ExposeRetryabilityWithoutProviderBody(int status, bool retryable)
        {
            var handler = new Handler { Send = (message, token) => Task.FromResult(Json("private provider body protocol-test-secret", (HttpStatusCode)status)) };
            using (var client = new HttpClient(handler))
            {
                var response = await Create(LlmProviderKind.Claude, Options(), client).QueryAsync(Request(), CancellationToken.None);
                Assert.AreEqual("HTTP_" + status, response.Error.Code);
                Assert.AreEqual(retryable, response.Error.IsRetryable);
                Assert.IsFalse(response.Error.Message.Contains("protocol-test-secret"));
                Assert.IsFalse(response.Error.Message.Contains("private provider body"));
            }
        }

        [TestCase("not-json", "INVALID_JSON")]
        [TestCase("{}", "EMPTY_RESPONSE")]
        public async Task MalformedAndEmptyResponses_FailValidation(string body, string code)
        {
            var handler = new Handler { Send = (message, token) => Task.FromResult(Json(body)) };
            using (var client = new HttpClient(handler))
            {
                var response = await Create(LlmProviderKind.Gemini, Options(), client).QueryAsync(Request(), CancellationToken.None);
                Assert.AreEqual(AiRequestStatus.ValidationFailed, response.Status);
                Assert.AreEqual(code, response.Error.Code);
            }
        }

        [Test]
        public async Task StructuredMode_RejectsNonJsonAnswer()
        {
            var options = Options(); options.StructuredJsonOutput = true;
            var handler = new Handler { Send = (message, token) => Task.FromResult(Json(Success(LlmProviderKind.Claude))) };
            using (var client = new HttpClient(handler))
                Assert.AreEqual("INVALID_JSON", (await Create(LlmProviderKind.Claude, options, client).QueryAsync(Request(), CancellationToken.None)).Error.Code);
        }

        [TestCase("http://external.example")]
        [TestCase("https://user:password@provider.example")]
        [TestCase("https://provider.example?key=secret")]
        [TestCase("https://provider.example#fragment")]
        public async Task UnsafeEndpoints_AreRejectedBeforeSendingCredentials(string endpoint)
        {
            var options = Options(); options.EndpointUrl = endpoint;
            var handler = new Handler { Send = (message, token) => throw new InvalidOperationException("Must not send") };
            using (var client = new HttpClient(handler))
            {
                Assert.AreEqual("INVALID_CONFIGURATION", (await Create(LlmProviderKind.Gemini, options, client).QueryAsync(Request(), CancellationToken.None)).Error.Code);
                Assert.AreEqual(0, handler.Calls);
            }
        }

        [Test]
        public async Task MissingCredential_DoesNotSendRequest()
        {
            var handler = new Handler { Send = (message, token) => throw new InvalidOperationException("Must not send") };
            using (var client = new HttpClient(handler))
            {
                var response = await Create(LlmProviderKind.Gemini, Options(), client, new Credential("")).QueryAsync(Request(), CancellationToken.None);
                Assert.AreEqual("MISSING_CREDENTIAL", response.Error.Code);
                Assert.AreEqual(0, handler.Calls);
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        public async Task Cancellation_IsDistinguishedFromDeadline(bool callerCancellation)
        {
            var options = Options(); options.TimeoutSeconds = callerCancellation ? 20 : 0.05f;
            var handler = new Handler { Send = async (message, token) => { await Task.Delay(10000, token); return Json("{}"); } };
            using (var client = new HttpClient(handler))
            using (var caller = new CancellationTokenSource())
            {
                if (callerCancellation) caller.CancelAfter(50);
                var response = await Create(LlmProviderKind.Claude, options, client).QueryAsync(Request(), caller.Token);
                Assert.AreEqual(callerCancellation ? AiRequestStatus.Cancelled : AiRequestStatus.TimedOut, response.Status);
            }
        }

        [TestCase("gemini", LlmProviderKind.Gemini, typeof(GeminiLlmProvider))]
        [TestCase("claude", LlmProviderKind.Claude, typeof(ClaudeLlmProvider))]
        [TestCase("azure_openai", LlmProviderKind.AzureOpenAi, typeof(AzureOpenAiLlmProvider))]
        public void WorkflowQuickBuilderAndProfileRouting_CreateNativeProviders(string mode, LlmProviderKind kind, Type expected)
        {
            var node = new WorkflowNode { ProviderMode = mode, EndpointUrl = "https://provider.example", Model = "model", AzureApiVersion = "custom-version" };
            Assert.IsInstanceOf(expected, WorkflowRunner.CreateProvider(node));
            Assert.IsInstanceOf(expected, AiApplicationStore.CreateProviderForApp(new AiApplicationDefinition { ProviderKind = kind }));
            var profile = ScriptableObject.CreateInstance<LlmProviderProfileAsset>();
            try
            {
                profile.providerKind = kind;
                profile.azureApiVersion = "test-version";
                XraiProfileInspectorHelper.ApplyProfileToNode(profile, node);
                Assert.AreEqual(mode, node.ProviderMode);
                Assert.AreEqual("test-version", node.AzureApiVersion);
                Assert.AreEqual(kind, XraiConfigResolver.ResolveLlmOptions(node, profile, null).ProviderKind);
                profile.providerKind = LlmProviderKind.Mock;
                XraiProfileInspectorHelper.CopyNodeToProfile(node, profile);
                Assert.AreEqual(kind, profile.providerKind);
                Assert.AreEqual("test-version", profile.azureApiVersion);
            }
            finally { UnityEngine.Object.DestroyImmediate(profile); }
        }

        [TestCase(LlmProviderKind.Gemini, "{\"models\":[{\"name\":\"models/test-model\",\"supportedGenerationMethods\":[\"generateContent\"]},{\"name\":\"models/embedding\",\"supportedGenerationMethods\":[\"embedContent\"]}]}")]
        [TestCase(LlmProviderKind.Claude, "{\"data\":[{\"id\":\"test-model\"}]}")]
        public async Task ModelDiscovery_UsesAuthenticatedNativeEndpoint(LlmProviderKind kind, string body)
        {
            var handler = new Handler { Send = (message, token) => { Assert.AreEqual(HttpMethod.Get, message.Method); return Task.FromResult(Json(body)); } };
            using (var client = new HttpClient(handler))
            {
                var result = await Create(kind, Options(), client).DiscoverModelsAsync();
                Assert.IsTrue(result.Success);
                CollectionAssert.AreEqual(new[] { "test-model" }, result.Models);
            }
        }
    }
}
