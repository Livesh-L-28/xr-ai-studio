using System;
using System.Collections;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using VRBuilder.Core;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Providers;
using XRAI.Toolkit.Runtime.Session;
using XRAI.Toolkit.VRBuilder;
using XRAI.Toolkit.VRBuilder.Behaviors;
using XRAI.Toolkit.VRBuilder.Conditions;

namespace XRAI.Toolkit.Tests.PlayMode
{
    public class ToolkitPhase2PlayModeTests
    {
        private HttpListener _listener;
        private int _port;
        private Func<HttpListenerContext, Task> _handler;
        private CancellationTokenSource _serverCts;

        [SetUp]
        public void SetUp()
        {
            AiSessionManager.ResetAll();
            AiToolkitRuntimeRegistry.Provider = null;
            AiToolkitRuntimeRegistry.ContextProvider = null;
        }

        [TearDown]
        public void TearDown()
        {
            StopTestServer();
            AiSessionManager.ResetAll();
            AiToolkitRuntimeRegistry.Provider = null;
        }

        private void StartTestServer(Func<HttpListenerContext, Task> handler)
        {
            _handler = handler;
            var tcp = new TcpListener(IPAddress.Loopback, 0);
            tcp.Start();
            _port = ((IPEndPoint)tcp.LocalEndpoint).Port;
            tcp.Stop();

            _listener = new HttpListener();
            _listener.Prefixes.Add($"http://127.0.0.1:{_port}/");
            _listener.Start();
            _serverCts = new CancellationTokenSource();

            Task.Run(async () =>
            {
                while (!_serverCts.IsCancellationRequested && _listener.IsListening)
                {
                    try
                    {
                        HttpListenerContext ctx = await _listener.GetContextAsync();
                        if (_handler != null)
                        {
                            await _handler(ctx);
                        }
                    }
                    catch
                    {
                        break;
                    }
                }
            });
        }

        private void StopTestServer()
        {
            _serverCts?.Cancel();
            try { _listener?.Stop(); } catch { }
            try { _listener?.Close(); } catch { }
            _listener = null;
        }

        [UnityTest]
        public IEnumerator AskAiBehavior_WithMockProvider_PreservesResponseAndTriggersSucceededCondition()
        {
            AiToolkitRuntimeRegistry.Provider = new MockAiAssistantProvider(shouldFail: false, simulatedDelayMs: 20);
            var behavior = new AskAiAssistantBehavior("What is COOL mode?", "sess-pm-1");
            var succeeded = new AiResponseSucceededCondition("sess-pm-1");

            IStageProcess behProc = behavior.GetActivatingProcess();
            behProc.Start();
            IEnumerator behLoop = behProc.Update();
            while (behLoop.MoveNext())
            {
                yield return behLoop.Current;
            }
            behProc.End();

            Assert.IsTrue(AiSessionManager.TryGetSession("sess-pm-1", out AiSessionContext sess));
            Assert.AreEqual(AiRequestStatus.Succeeded, sess.LastStatus);
            Assert.IsNotNull(sess.LastResponse);
            Assert.IsTrue(sess.LastResponse.Answer.Contains("[MOCK TEST RESPONSE]"));

            IStageProcess condProc = succeeded.GetActiveProcess();
            condProc.Start();
            Assert.IsFalse(condProc.Update().MoveNext());
            condProc.End();
            Assert.IsTrue(succeeded.Data.IsCompleted);
        }

        [UnityTest]
        public IEnumerator AskAiBehavior_WithMockFailure_TriggersFailedCondition()
        {
            AiToolkitRuntimeRegistry.Provider = new MockAiAssistantProvider(shouldFail: true, simulatedDelayMs: 10);
            var behavior = new AskAiAssistantBehavior("Trigger failure", "sess-pm-2");
            var failed = new AiResponseFailedCondition("sess-pm-2");
            var succeeded = new AiResponseSucceededCondition("sess-pm-2");

            IStageProcess behProc = behavior.GetActivatingProcess();
            behProc.Start();
            IEnumerator behLoop = behProc.Update();
            while (behLoop.MoveNext())
            {
                yield return behLoop.Current;
            }
            behProc.End();

            IStageProcess failProc = failed.GetActiveProcess();
            failProc.Start();
            Assert.IsFalse(failProc.Update().MoveNext());
            failProc.End();
            Assert.IsTrue(failed.Data.IsCompleted);

            IStageProcess succProc = succeeded.GetActiveProcess();
            succProc.Start();
            Assert.IsTrue(succProc.Update().MoveNext());
            succProc.FastForward();
            succProc.End();
            Assert.IsFalse(succeeded.Data.IsCompleted);
        }

        [UnityTest]
        public IEnumerator AskAiBehavior_FastForwardDuringPending_CancelsAndDoesNotTriggerSuccess()
        {
            AiToolkitRuntimeRegistry.Provider = new MockAiAssistantProvider(shouldFail: false, simulatedDelayMs: 2000);
            var behavior = new AskAiAssistantBehavior("Slow request", "sess-pm-ff");
            var succeeded = new AiResponseSucceededCondition("sess-pm-ff");

            IStageProcess behProc = behavior.GetActivatingProcess();
            behProc.Start();
            IEnumerator behLoop = behProc.Update();
            Assert.IsTrue(behLoop.MoveNext());
            yield return null;

            behProc.FastForward();
            behProc.End();

            IStageProcess succProc = succeeded.GetActiveProcess();
            succProc.Start();
            Assert.IsTrue(succProc.Update().MoveNext());
            succProc.End();
            Assert.IsFalse(succeeded.Data.IsCompleted);
        }

        [UnityTest]
        public IEnumerator RestProvider_ControlledServer_Handles200_400_401_500_Empty_InvalidJson_Timeout_Cancel_ConnFail()
        {
            // 1. HTTP 200 Valid JSON
            StartTestServer(async ctx =>
            {
                using var reader = new System.IO.StreamReader(ctx.Request.InputStream, Encoding.UTF8);
                string body = await reader.ReadToEndAsync();
                var req = Newtonsoft.Json.JsonConvert.DeserializeObject<AiQueryRequest>(body);
                string respJson = $"{{\"contract_version\":\"1.0\",\"request_id\":\"{req.RequestId}\",\"status\":\"Succeeded\",\"answer\":\"Controlled 200 OK\",\"citations\":[{{\"chunk_id\":\"c1\",\"section_title\":\"Test\"}}],\"response_origin\":\"controlled_test_server\",\"verification_status\":\"unverified\",\"backend_verified\":false}}";
                byte[] bytes = Encoding.UTF8.GetBytes(respJson);
                ctx.Response.StatusCode = 200;
                ctx.Response.ContentType = "application/json";
                await ctx.Response.OutputStream.WriteAsync(bytes, 0, bytes.Length);
                ctx.Response.Close();
            });

            var rest = new RestAiAssistantProvider(new AiRuntimeConfiguration { EndpointUrl = $"http://127.0.0.1:{_port}/query", TimeoutSeconds = 5f });
            Task<AiQueryResponse> t200 = rest.QueryAsync(new AiQueryRequest { Question = "200?" }, CancellationToken.None);
            while (!t200.IsCompleted) yield return null;
            Assert.AreEqual(AiRequestStatus.Succeeded, t200.Result.Status);
            Assert.AreEqual("Controlled 200 OK", t200.Result.Answer);
            StopTestServer();

            // 2. HTTP 400, 401, 500
            foreach (int code in new[] { 400, 401, 500 })
            {
                StartTestServer(async ctx =>
                {
                    ctx.Response.StatusCode = code;
                    byte[] bytes = Encoding.UTF8.GetBytes($"{{\"detail\":\"err {code}\"}}");
                    await ctx.Response.OutputStream.WriteAsync(bytes, 0, bytes.Length);
                    ctx.Response.Close();
                });
                var rErr = new RestAiAssistantProvider(new AiRuntimeConfiguration { EndpointUrl = $"http://127.0.0.1:{_port}/query", TimeoutSeconds = 5f });
                Task<AiQueryResponse> tErr = rErr.QueryAsync(new AiQueryRequest { Question = "err?" }, CancellationToken.None);
                while (!tErr.IsCompleted) yield return null;
                Assert.AreEqual(AiRequestStatus.Failed, tErr.Result.Status);
                Assert.AreEqual($"HTTP_{code}", tErr.Result.Error.Code);
                StopTestServer();
            }

            // 3. Empty response
            StartTestServer(async ctx =>
            {
                ctx.Response.StatusCode = 200;
                await Task.CompletedTask;
                ctx.Response.Close();
            });
            var rEmpty = new RestAiAssistantProvider(new AiRuntimeConfiguration { EndpointUrl = $"http://127.0.0.1:{_port}/query", TimeoutSeconds = 5f });
            Task<AiQueryResponse> tEmpty = rEmpty.QueryAsync(new AiQueryRequest { Question = "empty?" }, CancellationToken.None);
            while (!tEmpty.IsCompleted) yield return null;
            Assert.AreEqual(AiRequestStatus.ValidationFailed, tEmpty.Result.Status);
            StopTestServer();

            // 4. Invalid JSON
            StartTestServer(async ctx =>
            {
                ctx.Response.StatusCode = 200;
                byte[] bytes = Encoding.UTF8.GetBytes("{invalid");
                await ctx.Response.OutputStream.WriteAsync(bytes, 0, bytes.Length);
                ctx.Response.Close();
            });
            var rInvalid = new RestAiAssistantProvider(new AiRuntimeConfiguration { EndpointUrl = $"http://127.0.0.1:{_port}/query", TimeoutSeconds = 5f });
            Task<AiQueryResponse> tInvalid = rInvalid.QueryAsync(new AiQueryRequest { Question = "invalid?" }, CancellationToken.None);
            while (!tInvalid.IsCompleted) yield return null;
            Assert.AreEqual(AiRequestStatus.ValidationFailed, tInvalid.Result.Status);
            StopTestServer();

            // 5. Timeout
            StartTestServer(async ctx =>
            {
                await Task.Delay(1500);
                try { ctx.Response.Close(); } catch { }
            });
            var rTimeout = new RestAiAssistantProvider(new AiRuntimeConfiguration { EndpointUrl = $"http://127.0.0.1:{_port}/query", TimeoutSeconds = 0.25f });
            Task<AiQueryResponse> tTimeout = rTimeout.QueryAsync(new AiQueryRequest { Question = "timeout?" }, CancellationToken.None);
            while (!tTimeout.IsCompleted) yield return null;
            Assert.AreEqual(AiRequestStatus.TimedOut, tTimeout.Result.Status);
            StopTestServer();

            // 6. Cancellation
            StartTestServer(async ctx =>
            {
                await Task.Delay(1500);
                try { ctx.Response.Close(); } catch { }
            });
            var cts = new CancellationTokenSource();
            var rCancel = new RestAiAssistantProvider(new AiRuntimeConfiguration { EndpointUrl = $"http://127.0.0.1:{_port}/query", TimeoutSeconds = 10f });
            Task<AiQueryResponse> tCancel = rCancel.QueryAsync(new AiQueryRequest { Question = "cancel?" }, cts.Token);
            yield return null;
            cts.Cancel();
            while (!tCancel.IsCompleted) yield return null;
            Assert.AreEqual(AiRequestStatus.Cancelled, tCancel.Result.Status);
            StopTestServer();

            // 7. Connection failure (closed port)
            var rConn = new RestAiAssistantProvider(new AiRuntimeConfiguration { EndpointUrl = $"http://127.0.0.1:{_port}/query", TimeoutSeconds = 10f });
            Task<AiQueryResponse> tConn = rConn.QueryAsync(new AiQueryRequest { Question = "conn?" }, CancellationToken.None);
            while (!tConn.IsCompleted) yield return null;
            Assert.AreEqual(AiRequestStatus.Failed, tConn.Result.Status);
        }

        [UnityTest]
        public IEnumerator SceneReload_ClearsTransientSessionState()
        {
            AiSessionManager.BeginSession("proc-scene", "sess-scene");
            Assert.IsTrue(AiSessionManager.TryGetSession("sess-scene", out _));

            Scene tempScene = SceneManager.CreateScene("TempTestScene");
            yield return null;
            AsyncOperation unloadOp = SceneManager.UnloadSceneAsync(tempScene);
            while (unloadOp != null && !unloadOp.isDone)
            {
                yield return null;
            }

            Assert.IsFalse(AiSessionManager.TryGetSession("sess-scene", out _));
        }
    }
}
