using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace XRAI.Toolkit.Studio.Editor
{
    public enum XraiLocalServiceKind { Core, Vector, Yolo, Voice }

    /// <summary>Launches explicitly configured services and owns only its child process.</summary>
    public sealed class XraiLocalServiceLauncher : IDisposable
    {
        private readonly HttpClient _http = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
        private readonly ConcurrentQueue<string> _errors = new ConcurrentQueue<string>();
        private Process _process;
        public bool IsRunning
        {
            get { try { return _process != null && !_process.HasExited; } catch (InvalidOperationException) { return false; } }
        }
        public int? ProcessId => IsRunning ? (int?)_process.Id : null;
        public string LastDiagnostic { get; private set; } = "Not started.";

        public static string ModuleFor(XraiLocalServiceKind kind)
        {
            switch (kind)
            {
                case XraiLocalServiceKind.Core: return "xrai_fastapi_service";
                case XraiLocalServiceKind.Vector: return "xrai_vector_service";
                case XraiLocalServiceKind.Yolo: return "xrai_yolo_service";
                case XraiLocalServiceKind.Voice: return "VoiceServices.voice_server";
                default: throw new ArgumentOutOfRangeException(nameof(kind));
            }
        }

        public static bool IsExpectedHealthResponse(XraiLocalServiceKind kind, string json)
        {
            try
            {
                var value = JObject.Parse(json);
                string status = (string)value["status"];
                bool unloadedVoice = kind == XraiLocalServiceKind.Voice && status == "not_ready"
                    && (string)value["service"] == "xrai-voice";
                if (status != "ok" && !unloadedVoice) return false;
                switch (kind)
                {
                    case XraiLocalServiceKind.Core: return (string)value["service"] == "xrai-fastapi-backend";
                    case XraiLocalServiceKind.Vector:
                        string engine = Environment.GetEnvironmentVariable("XRAI_VECTOR_ENGINE");
                        if (string.IsNullOrWhiteSpace(engine)) engine = "faiss";
                        return (string)value["service"] == "xrai-" + engine;
                    case XraiLocalServiceKind.Yolo: return (string)value["service"] == "xrai-yolo-gpu";
                    case XraiLocalServiceKind.Voice:
                        return (string)value["service"] == "xrai-voice" && ((string)value["stt"] ?? "").StartsWith("faster-whisper:", StringComparison.Ordinal)
                            && ((string)value["tts"] ?? "").StartsWith("kokoro-onnx:", StringComparison.Ordinal);
                    default: return false;
                }
            }
            catch (Newtonsoft.Json.JsonException) { return false; }
            catch (ArgumentException) { return false; }
            catch (InvalidCastException) { return false; }
        }

        public static void ValidateConfiguration(string python, string serviceRoot, XraiLocalServiceKind kind, int port)
        {
            if (string.IsNullOrWhiteSpace(python) || !Path.IsPathRooted(python) || !File.Exists(python))
                throw new ArgumentException("Select the absolute path to an installed Python executable, preferably in an isolated service environment.");
            if (string.IsNullOrWhiteSpace(serviceRoot) || !Path.IsPathRooted(serviceRoot) || !Directory.Exists(serviceRoot))
                throw new ArgumentException("Select the Services directory from the installed framework service bundle.");
            string script = Path.Combine(serviceRoot, ModuleFor(kind).Replace('.', Path.DirectorySeparatorChar) + ".py");
            if (!File.Exists(script)) throw new FileNotFoundException("The selected service is missing from the configured service bundle.", script);
            if (port < 1024 || port > 65535) throw new ArgumentOutOfRangeException(nameof(port), "Use a local TCP port from 1024 through 65535.");
        }

        public async Task StartAsync(string python, string serviceRoot, XraiLocalServiceKind kind, int port, CancellationToken cancellationToken)
        {
            if (IsRunning) throw new InvalidOperationException("Stop the managed service before starting another one.");
            ValidateConfiguration(python, serviceRoot, kind, port);
            var probe = new TcpListener(IPAddress.Loopback, port);
            try { probe.Start(); } catch (SocketException) { throw new InvalidOperationException($"Port {port} is unavailable. Choose another port or stop its owner separately."); }
            finally { probe.Stop(); }
            Stop();
            while (_errors.TryDequeue(out _)) { }
            var start = new ProcessStartInfo(python, $"-m uvicorn {ModuleFor(kind)}:app --host 127.0.0.1 --port {port}")
            {
                WorkingDirectory = serviceRoot,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true
            };
            _process = new Process { StartInfo = start };
            _process.ErrorDataReceived += (sender, e) =>
            {
                if (string.IsNullOrWhiteSpace(e.Data)) return;
                _errors.Enqueue(e.Data);
                while (_errors.Count > 12) _errors.TryDequeue(out _);
            };
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!_process.Start()) throw new InvalidOperationException("Python could not be started.");
                _process.BeginErrorReadLine();
                using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                {
                    timeout.CancelAfter(TimeSpan.FromSeconds(45));
                    while (true)
                    {
                        timeout.Token.ThrowIfCancellationRequested();
                        if (!IsRunning) throw new InvalidOperationException("Service exited before becoming healthy. " + string.Join("\n", _errors.ToArray()));
                        try
                        {
                            using (var request = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{port}/health"))
                            {
                                if (kind == XraiLocalServiceKind.Vector || kind == XraiLocalServiceKind.Core)
                                {
                                    string token = Environment.GetEnvironmentVariable(kind == XraiLocalServiceKind.Vector ? "XRAI_VECTOR_TOKEN" : "XRAI_SERVICE_TOKEN");
                                    if (!string.IsNullOrEmpty(token)) request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
                                }
                                using (var response = await _http.SendAsync(request, timeout.Token))
                                {
                                    if (response.StatusCode == HttpStatusCode.Unauthorized || response.StatusCode == HttpStatusCode.Forbidden)
                                        throw new InvalidOperationException("Health authentication was rejected. Check the service token environment variable before starting Unity.");
                                    string healthJson = await response.Content.ReadAsStringAsync();
                                    if (response.IsSuccessStatusCode && IsRunning && IsExpectedHealthResponse(kind, healthJson))
                                    {
                                        bool modelsReady = kind != XraiLocalServiceKind.Voice || (string)JObject.Parse(healthJson)["status"] == "ok";
                                        LastDiagnostic = modelsReady
                                            ? $"Healthy: {kind}, PID {_process.Id}, http://127.0.0.1:{port}"
                                            : $"Voice process running (PID {_process.Id}); models are not loaded. Provision local models and verify /stt and /tts inference before acceptance.";
                                        return;
                                    }
                                }
                            }
                        }
                        catch (HttpRequestException) { }
                        catch (OperationCanceledException) when (!timeout.IsCancellationRequested) { }
                        await Task.Delay(250, timeout.Token);
                    }
                }
            }
            catch (Exception ex)
            {
                LastDiagnostic = ex is OperationCanceledException
                    ? "Startup cancelled or health check timed out. Check service dependencies and model paths." : ex.Message;
                Stop();
                throw;
            }
        }

        public void Stop()
        {
            var owned = _process;
            _process = null;
            if (owned == null) return;
            try { if (!owned.HasExited) { owned.Kill(); owned.WaitForExit(3000); } }
            catch (InvalidOperationException) { /* Process exited, or Start failed before assigning a PID. */ }
            finally { owned.Dispose(); }
        }
        public void Dispose() { Stop(); _http.Dispose(); }
    }
}
