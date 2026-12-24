using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace XRAI.Toolkit.Runtime.Tools
{
    public sealed class McpToolInfo
    {
        public string Name = string.Empty;
        public string Description = string.Empty;
        public string InputSchemaJson = "{}";
    }

    public sealed class McpCallResult
    {
        public bool Succeeded;
        public string ContentText = string.Empty;
        public string ErrorMessage = string.Empty;
    }

    /// <summary>
    /// Minimal real MCP JSON-RPC 2.0 HTTP client supporting initialize, tools/list, and tools/call.
    /// Uses an injectable HttpMessageHandler for isolated contract testing without external servers.
    /// </summary>
    public sealed class McpHttpJsonRpcClient : IDisposable
    {
        private readonly HttpClient _http;
        private readonly string _endpointUrl;
        private int _nextId;

        public bool IsInitialized { get; private set; }
        public string ServerProtocolVersion { get; private set; } = string.Empty;

        public McpHttpJsonRpcClient(string endpointUrl, HttpMessageHandler handler = null, TimeSpan? timeout = null)
        {
            if (string.IsNullOrWhiteSpace(endpointUrl))
                throw new ArgumentException("MCP endpoint URL is required.");
            _endpointUrl = endpointUrl.Trim();
            _http = handler != null ? new HttpClient(handler, disposeHandler: false) : new HttpClient();
            _http.Timeout = timeout ?? TimeSpan.FromSeconds(20);
        }

        public async Task<bool> InitializeAsync(string clientName = "xr-ai-studio", string clientVersion = "2.0.0", CancellationToken cancellationToken = default)
        {
            var parms = new JObject
            {
                ["protocolVersion"] = "2024-11-05",
                ["capabilities"] = new JObject(),
                ["clientInfo"] = new JObject { ["name"] = clientName, ["version"] = clientVersion }
            };
            var res = await SendRpcAsync("initialize", parms, cancellationToken).ConfigureAwait(false);
            if (res?["result"] is JObject resultObj)
            {
                ServerProtocolVersion = resultObj["protocolVersion"]?.ToString() ?? string.Empty;
                IsInitialized = true;
                return true;
            }
            return false;
        }

        public async Task<IReadOnlyList<McpToolInfo>> ListToolsAsync(CancellationToken cancellationToken = default)
        {
            var list = new List<McpToolInfo>();
            var res = await SendRpcAsync("tools/list", new JObject(), cancellationToken).ConfigureAwait(false);
            if (res?.SelectToken("result.tools") is JArray arr)
            {
                foreach (var t in arr)
                {
                    list.Add(new McpToolInfo
                    {
                        Name = t["name"]?.ToString() ?? string.Empty,
                        Description = t["description"]?.ToString() ?? string.Empty,
                        InputSchemaJson = t["inputSchema"]?.ToString(Formatting.None) ?? "{}"
                    });
                }
            }
            return list;
        }

        public async Task<McpCallResult> CallToolAsync(string toolName, JObject arguments, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(toolName))
                return new McpCallResult { Succeeded = false, ErrorMessage = "Tool name is required." };

            var parms = new JObject
            {
                ["name"] = toolName,
                ["arguments"] = arguments ?? new JObject()
            };
            var res = await SendRpcAsync("tools/call", parms, cancellationToken).ConfigureAwait(false);
            if (res == null)
                return new McpCallResult { Succeeded = false, ErrorMessage = "Empty JSON-RPC response." };

            if (res["error"] != null)
                return new McpCallResult { Succeeded = false, ErrorMessage = res["error"]["message"]?.ToString() ?? "MCP RPC error." };

            string text = res.SelectToken("result.content[0].text")?.ToString() ?? res["result"]?.ToString(Formatting.None) ?? string.Empty;
            return new McpCallResult { Succeeded = true, ContentText = text };
        }

        private async Task<JObject> SendRpcAsync(string method, JObject parms, CancellationToken cancellationToken)
        {
            int id = Interlocked.Increment(ref _nextId);
            var payload = new JObject
            {
                ["jsonrpc"] = "2.0",
                ["id"] = id,
                ["method"] = method,
                ["params"] = parms ?? new JObject()
            };
            using (var content = new StringContent(payload.ToString(Formatting.None), Encoding.UTF8, "application/json"))
            using (var response = await _http.PostAsync(_endpointUrl, content, cancellationToken).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                string json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                return JObject.Parse(json);
            }
        }

        public void Dispose() => _http?.Dispose();
    }
}
