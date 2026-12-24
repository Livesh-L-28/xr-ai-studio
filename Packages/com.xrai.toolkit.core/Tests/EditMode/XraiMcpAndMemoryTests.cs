using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using XRAI.Toolkit.Runtime.Memory;
using XRAI.Toolkit.Runtime.Tools;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiMcpAndMemoryTests
    {
        private sealed class FakeMcpHandler : HttpMessageHandler
        {
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                string body = await request.Content.ReadAsStringAsync();
                var rpc = JObject.Parse(body);
                string method = rpc["method"]?.ToString();
                string respJson;
                if (method == "initialize")
                    respJson = "{\"jsonrpc\":\"2.0\",\"id\":1,\"result\":{\"protocolVersion\":\"2024-11-05\"}}";
                else if (method == "tools/list")
                    respJson = "{\"jsonrpc\":\"2.0\",\"id\":2,\"result\":{\"tools\":[{\"name\":\"get_status\",\"description\":\"Reads status\"}]}}";
                else
                    respJson = "{\"jsonrpc\":\"2.0\",\"id\":3,\"result\":{\"content\":[{\"type\":\"text\",\"text\":\"status=ok\"}]}}";

                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(respJson, Encoding.UTF8, "application/json")
                };
            }
        }

        [Test]
        public async Task McpClient_InitializeListAndCallTool_Works()
        {
            using (var client = new McpHttpJsonRpcClient("http://localhost:9999/mcp", new FakeMcpHandler()))
            {
                Assert.IsTrue(await client.InitializeAsync());
                Assert.IsTrue(client.IsInitialized);
                Assert.AreEqual("2024-11-05", client.ServerProtocolVersion);

                var tools = await client.ListToolsAsync();
                Assert.AreEqual(1, tools.Count);
                Assert.AreEqual("get_status", tools[0].Name);

                var res = await client.CallToolAsync("get_status", new JObject());
                Assert.IsTrue(res.Succeeded);
                Assert.AreEqual("status=ok", res.ContentText);
            }
        }

        [Test]
        public void SemanticEpisodicMemory_IsolatesSessionsAndRanksByCosine()
        {
            var store = new SemanticEpisodicMemoryStore();
            store.AddSemantic("s1", "valve open", new[] { 1f, 0f, 0f });
            store.AddSemantic("s1", "pump off", new[] { 0f, 1f, 0f });
            store.AddSemantic("s2", "other session", new[] { 1f, 0f, 0f });

            var hits = store.SearchSemantic("s1", new[] { 0.9f, 0.1f, 0f }, topK: 1);
            Assert.AreEqual(1, hits.Count);
            Assert.AreEqual("valve open", hits[0].Content);

            store.AddEpisode("s1", "action", "Opened valve V-102");
            Assert.AreEqual(1, store.GetEpisodes("s1").Count);
            Assert.AreEqual(0, store.GetEpisodes("s2").Count);
            Assert.IsTrue(store.ExportSessionJson("s1").Contains("Opened valve V-102"));
        }
    }
}
