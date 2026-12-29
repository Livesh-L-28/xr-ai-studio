using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using XRAI.Toolkit.Runtime.Memory;
using XRAI.Toolkit.Runtime.Providers;
using XRAI.Toolkit.Studio.Editor;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiManagementOperationsTests
    {
        private string _directory;
        private string _session;
        private string StorePath => Path.Combine(_directory, "memory.json");

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "xrai-management-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_directory);
            _session = "management-" + Guid.NewGuid().ToString("N");
        }

        [TearDown]
        public void TearDown()
        {
            SessionMemoryStore.ClearSession(_session);
            SessionMemoryStore.ClearSession(_session + "-other");
            Directory.Delete(_directory, true);
        }

        [Test]
        public void SessionInspectionRedactsAndDoesNotMutateRuntimeTurns()
        {
            SessionMemoryStore.AppendTurn(_session, "user", "Use api_key=private-value safely");
            var snapshot = XraiManagementOperations.InspectMemory(_session, false);
            Assert.IsTrue(snapshot.Exists);
            StringAssert.DoesNotContain("private-value", snapshot.Turns[0].Content);
            StringAssert.Contains("[REDACTED]", snapshot.Turns[0].Content);
            snapshot.Turns[0].Content = "changed only in the snapshot";
            StringAssert.Contains("private-value", SessionMemoryStore.GetTurns(_session)[0].Content);
        }

        [Test]
        public void ClearingSessionPreservesOtherSessionsAndPersistentStorage()
        {
            SessionMemoryStore.AppendTurn(_session, "user", "selected");
            SessionMemoryStore.AppendTurn(_session + "-other", "user", "keep");
            PersistentMemoryStore.SaveSession(_session, SessionMemoryStore.GetTurns(_session), enablePersistence: true, overridePath: StorePath);
            Assert.IsTrue(XraiManagementOperations.ClearMemory(_session, false, StorePath));
            Assert.AreEqual(0, SessionMemoryStore.GetTurns(_session).Count);
            Assert.AreEqual(1, SessionMemoryStore.GetTurns(_session + "-other").Count);
            Assert.IsNotNull(PersistentMemoryStore.LoadSession(_session, StorePath));
        }

        [Test]
        public void PersistentDeletionPreservesOtherSessionsAndSessionMemory()
        {
            SessionMemoryStore.AppendTurn(_session, "user", "selected");
            PersistentMemoryStore.SaveSession(_session, SessionMemoryStore.GetTurns(_session), enablePersistence: true, overridePath: StorePath);
            PersistentMemoryStore.SaveSession(_session + "-other", SessionMemoryStore.GetTurns(_session), enablePersistence: true, overridePath: StorePath);
            Assert.IsTrue(XraiManagementOperations.ClearMemory(_session, true, StorePath));
            Assert.IsNull(PersistentMemoryStore.LoadSession(_session, StorePath));
            Assert.IsNotNull(PersistentMemoryStore.LoadSession(_session + "-other", StorePath));
            Assert.AreEqual(1, SessionMemoryStore.GetTurns(_session).Count);
            Assert.IsFalse(XraiManagementOperations.ClearMemory(_session, true, StorePath));
        }

        [Test]
        public void PersistentInspectionAndExportRedactExistingUnredactedFiles()
        {
            File.WriteAllText(StorePath, "{\"" + _session + "\":{\"Summary\":\"password=private-summary\",\"Turns\":[{\"Role\":\"user\",\"Content\":\"Bearer private-access-token\"}]}}");
            string original = File.ReadAllText(StorePath);
            string destination = Path.Combine(_directory, "export.json");
            Assert.AreEqual(1, XraiManagementOperations.ExportMemory(_session, true, destination, StorePath));
            JObject exported = JObject.Parse(File.ReadAllText(destination));
            Assert.AreEqual(_session, (string)exported["SessionId"]);
            StringAssert.DoesNotContain("private-summary", File.ReadAllText(destination));
            StringAssert.DoesNotContain("private-access-token", File.ReadAllText(destination));
            Assert.AreEqual(original, File.ReadAllText(StorePath));
        }

        [TestCase("not JSON")]
        [TestCase("null")]
        [TestCase("[]")]
        [TestCase("{\"session\":null}")]
        public void InvalidPersistentFileIsReportedAndPreserved(string payload)
        {
            File.WriteAllText(StorePath, payload);
            Assert.Throws<InvalidDataException>(() => XraiManagementOperations.InspectMemory(_session, true, StorePath));
            Assert.Throws<InvalidDataException>(() => XraiManagementOperations.ClearMemory(_session, true, StorePath));
            Assert.AreEqual(payload, File.ReadAllText(StorePath));
        }

        [Test]
        public void ExportRejectsNormalizedPersistentStorePathBeforeWriting()
        {
            File.WriteAllText(StorePath, "{}");
            string alias = Path.Combine(_directory, ".", "memory.json");
            Assert.Throws<ArgumentException>(() => XraiManagementOperations.ExportMemory(_session, true, alias, StorePath));
            Assert.AreEqual("{}", File.ReadAllText(StorePath));
        }

        [Test]
        public void EmptySessionIdCannotInspectClearOrExport()
        {
            Assert.Throws<ArgumentException>(() => XraiManagementOperations.InspectMemory(" ", false));
            Assert.Throws<ArgumentException>(() => XraiManagementOperations.ClearMemory(null, true, StorePath));
            Assert.Throws<ArgumentException>(() => XraiManagementOperations.ExportMemory("", false, Path.Combine(_directory, "export.json")));
            Assert.IsFalse(File.Exists(Path.Combine(_directory, "export.json")));
        }

        [Test]
        public async Task MockAndUnsupportedProfilesCannotReportVerifiedConnectivity()
        {
            foreach (var kind in new[] { LlmProviderKind.Mock, LlmProviderKind.GenericRest, LlmProviderKind.AzureOpenAi })
            {
                var result = await XraiManagementOperations.DiscoverProviderModelsAsync(new LlmGenerationOptions { ProviderKind = kind }, CancellationToken.None);
                Assert.IsFalse(result.DiscoverySucceeded);
                Assert.IsFalse(result.SelectedModelAvailable);
                StringAssert.Contains("unverified", result.Message);
            }
        }

        [Test]
        public async Task DiscoveryReportsInvalidEndpointAndCancellationWithoutSuccess()
        {
            var invalid = await XraiManagementOperations.DiscoverProviderModelsAsync(new LlmGenerationOptions
            { ProviderKind = LlmProviderKind.Ollama, EndpointUrl = "not a URL" }, CancellationToken.None);
            Assert.IsFalse(invalid.DiscoverySucceeded);
            using (var cancelled = new CancellationTokenSource())
            {
                cancelled.Cancel();
                var result = await XraiManagementOperations.DiscoverProviderModelsAsync(new LlmGenerationOptions
                { ProviderKind = LlmProviderKind.Ollama }, cancelled.Token);
                Assert.IsFalse(result.DiscoverySucceeded);
                StringAssert.Contains("cancelled", result.Message);
            }
        }

        [Test]
        public async Task OllamaDiscoveryUsesHttpAndDeduplicatesModelIdsWithoutClaimingInference()
        {
            using (var server = new DiscoveryServer("{\"models\":[{\"name\":\"configured:latest\"},{\"name\":\"configured:latest\"},{\"name\":\"other\"}]}"))
            {
                var result = await XraiManagementOperations.DiscoverProviderModelsAsync(new LlmGenerationOptions
                { ProviderKind = LlmProviderKind.Ollama, EndpointUrl = server.Endpoint, Model = "configured" }, CancellationToken.None);
                await server.Completion;
                Assert.IsTrue(result.DiscoverySucceeded);
                Assert.IsTrue(result.SelectedModelAvailable);
                Assert.AreEqual(2, result.Models.Count);
                StringAssert.StartsWith("GET /api/tags ", server.RequestLine);
                StringAssert.Contains("Inference remains unverified", result.Message);
            }
        }

        [Test]
        public async Task OpenAiDiscoveryDoesNotMarkMissingConfiguredModelAvailable()
        {
            using (var server = new DiscoveryServer("{\"data\":[{\"id\":\"other-model\"}]}"))
            {
                var result = await XraiManagementOperations.DiscoverProviderModelsAsync(new LlmGenerationOptions
                { ProviderKind = LlmProviderKind.OpenAiCompatible, EndpointUrl = server.Endpoint, Model = "missing" }, CancellationToken.None);
                await server.Completion;
                Assert.IsTrue(result.DiscoverySucceeded);
                Assert.IsFalse(result.SelectedModelAvailable);
                StringAssert.Contains("not listed", result.Message);
            }
        }

        [Test]
        public async Task HttpFailureIsVisibleAndCredentialsInProviderErrorAreRedacted()
        {
            using (var server = new DiscoveryServer("api_key=private-error", "401 Unauthorized"))
            {
                var result = await XraiManagementOperations.DiscoverProviderModelsAsync(new LlmGenerationOptions
                { ProviderKind = LlmProviderKind.Ollama, EndpointUrl = server.Endpoint }, CancellationToken.None);
                await server.Completion;
                Assert.IsFalse(result.DiscoverySucceeded);
                Assert.IsFalse(result.SelectedModelAvailable);
                StringAssert.Contains("401", result.Message);
                StringAssert.DoesNotContain("private-error", result.Message);
            }
        }

        private sealed class DiscoveryServer : IDisposable
        {
            private readonly TcpListener _listener;
            public string Endpoint { get; }
            public Task Completion { get; }
            public string RequestLine { get; private set; }

            public DiscoveryServer(string json, string status = "200 OK")
            {
                _listener = new TcpListener(IPAddress.Loopback, 0);
                _listener.Start();
                Endpoint = "http://127.0.0.1:" + ((IPEndPoint)_listener.LocalEndpoint).Port;
                Completion = RespondAsync(json, status);
            }

            private async Task RespondAsync(string json, string status)
            {
                using (TcpClient client = await _listener.AcceptTcpClientAsync())
                using (NetworkStream stream = client.GetStream())
                using (var reader = new StreamReader(stream, Encoding.ASCII, false, 1024, true))
                {
                    RequestLine = await reader.ReadLineAsync();
                    string line;
                    do { line = await reader.ReadLineAsync(); } while (!string.IsNullOrEmpty(line));
                    byte[] body = Encoding.UTF8.GetBytes(json);
                    byte[] header = Encoding.ASCII.GetBytes("HTTP/1.1 " + status + "\r\nContent-Type: application/json\r\nContent-Length: " + body.Length + "\r\nConnection: close\r\n\r\n");
                    await stream.WriteAsync(header, 0, header.Length);
                    await stream.WriteAsync(body, 0, body.Length);
                }
            }

            public void Dispose() => _listener.Stop();
        }
    }
}
