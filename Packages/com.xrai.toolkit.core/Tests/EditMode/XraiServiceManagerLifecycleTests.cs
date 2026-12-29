using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using XRAI.Toolkit.Studio.Editor;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiServiceManagerLifecycleTests
    {
        private string _root;
        private string _python;

        [SetUp]
        public void Setup()
        {
            _root = Path.Combine(Path.GetTempPath(), "xrai-service-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
            _python = Path.Combine(_root, "configured-python.exe");
            File.WriteAllText(_python, "configuration fixture; never executed");
            File.WriteAllText(Path.Combine(_root, "xrai_fastapi_service.py"), "# configuration fixture");
        }

        [TearDown]
        public void Cleanup() { Directory.Delete(_root, true); }

        [Test]
        public void HealthCheckRejectsGenericSuccessAndWrongServiceIdentity()
        {
            Assert.IsFalse(XraiLocalServiceLauncher.IsExpectedHealthResponse(XraiLocalServiceKind.Core, "{\"status\":\"ok\"}"));
            Assert.IsFalse(XraiLocalServiceLauncher.IsExpectedHealthResponse(XraiLocalServiceKind.Core, "{\"status\":\"ok\",\"service\":\"xrai-yolo-gpu\"}"));
            Assert.IsFalse(XraiLocalServiceLauncher.IsExpectedHealthResponse(XraiLocalServiceKind.Core, "<html>OK</html>"));
            Assert.IsTrue(XraiLocalServiceLauncher.IsExpectedHealthResponse(XraiLocalServiceKind.Core, "{\"status\":\"ok\",\"service\":\"xrai-fastapi-backend\"}"));
        }

        [Test]
        public void UnloadedVoiceServiceCanStartWithoutClaimingInferenceReadiness()
        {
            Assert.IsTrue(XraiLocalServiceLauncher.IsExpectedHealthResponse(XraiLocalServiceKind.Voice,
                "{\"status\":\"not_ready\",\"service\":\"xrai-voice\",\"stt\":\"faster-whisper:tiny.en\",\"tts\":\"kokoro-onnx:v1.0\"}"));
            Assert.IsFalse(XraiLocalServiceLauncher.IsExpectedHealthResponse(XraiLocalServiceKind.Core,
                "{\"status\":\"not_ready\",\"service\":\"xrai-fastapi-backend\"}"));
        }

        [Test]
        public void MissingServiceBundleIsRejectedWithoutDevelopmentProjectFallback()
        {
            Assert.Throws<FileNotFoundException>(() => XraiLocalServiceLauncher.ValidateConfiguration(_python, _root, XraiLocalServiceKind.Yolo, 8765));
            Assert.Throws<ArgumentException>(() => XraiLocalServiceLauncher.ValidateConfiguration("python", _root, XraiLocalServiceKind.Core, 8765));
            Assert.Throws<ArgumentOutOfRangeException>(() => XraiLocalServiceLauncher.ValidateConfiguration(_python, _root, XraiLocalServiceKind.Core, 80));
        }

        [Test]
        public async Task PortConflictPreservesExistingListenerAndDoesNotStartProcess()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            try
            {
                int port = ((IPEndPoint)listener.LocalEndpoint).Port;
                using (var launcher = new XraiLocalServiceLauncher())
                {
                    var error = Assert.ThrowsAsync<InvalidOperationException>(async () => await launcher.StartAsync(_python, _root, XraiLocalServiceKind.Core, port, CancellationToken.None));
                    StringAssert.Contains("unavailable", error.Message);
                    Assert.IsFalse(launcher.IsRunning);
                    using (var client = new TcpClient())
                    {
                        await client.ConnectAsync(IPAddress.Loopback, port);
                        Assert.IsTrue(client.Connected, "The unrelated listener must remain available.");
                    }
                }
            }
            finally { listener.Stop(); }
        }

        [Test]
        public void PreCancelledStartupDoesNotExecuteConfiguredProgram()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            using (var launcher = new XraiLocalServiceLauncher())
            using (var cancellation = new CancellationTokenSource())
            {
                cancellation.Cancel();
                Assert.CatchAsync<OperationCanceledException>(async () => await launcher.StartAsync(_python, _root, XraiLocalServiceKind.Core, port, cancellation.Token));
                Assert.IsFalse(launcher.IsRunning);
                Assert.IsNull(launcher.ProcessId);
                launcher.Stop();
            }
        }
    }
}
