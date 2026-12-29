using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace XRAI.Toolkit.Studio.Editor
{
    /// <summary>Persistent service bundle configuration, live checks and owned process lifecycle.</summary>
    public sealed class XraiAiServiceManagerWindow : EditorWindow
    {
        private Vector2 _scroll;
        private string _python, _serviceRoot, _ollamaUrl, _healthUrl;
        private int _port;
        private XraiLocalServiceKind _kind;
        private string _status = "Not checked.";
        private string _ollamaStatus = "Not checked.";
        private readonly List<string> _models = new List<string>();
        private XraiLocalServiceLauncher _launcher;
        private CancellationTokenSource _lifetime;
        private bool _busy;
        private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(4) };
        private string PreferenceKey => "XRAI.ServiceManager." + Application.dataPath + ".";

        [MenuItem("Tools/XR AI Toolkit/AI Service Manager")]
        public static void ShowWindow()
        {
            var window = GetWindow<XraiAiServiceManagerWindow>("AI Service Manager");
            window.minSize = new Vector2(620, 520);
            window.Show();
        }

        private void OnEnable()
        {
            _python = EditorPrefs.GetString(PreferenceKey + "python", string.Empty);
            _serviceRoot = EditorPrefs.GetString(PreferenceKey + "root", string.Empty);
            _ollamaUrl = EditorPrefs.GetString(PreferenceKey + "ollama", "http://127.0.0.1:11434");
            _kind = (XraiLocalServiceKind)EditorPrefs.GetInt(PreferenceKey + "kind", 0);
            if (!Enum.IsDefined(typeof(XraiLocalServiceKind), _kind)) _kind = XraiLocalServiceKind.Core;
            _port = EditorPrefs.GetInt(PreferenceKey + "port", 8765);
            _healthUrl = EditorPrefs.GetString(PreferenceKey + "health", "http://127.0.0.1:8765/health");
            _launcher = new XraiLocalServiceLauncher();
            _lifetime = new CancellationTokenSource();
            AssemblyReloadEvents.beforeAssemblyReload += StopForReload;
            EditorApplication.quitting += StopForReload;
        }

        private void SaveSettings()
        {
            EditorPrefs.SetString(PreferenceKey + "python", _python ?? string.Empty);
            EditorPrefs.SetString(PreferenceKey + "root", _serviceRoot ?? string.Empty);
            EditorPrefs.SetString(PreferenceKey + "ollama", _ollamaUrl ?? string.Empty);
            EditorPrefs.SetInt(PreferenceKey + "kind", (int)_kind);
            EditorPrefs.SetInt(PreferenceKey + "port", _port);
            EditorPrefs.SetString(PreferenceKey + "health", _healthUrl ?? string.Empty);
        }

        private void StopForReload()
        {
            _lifetime?.Cancel();
            _launcher?.Stop();
        }

        private void OnDisable()
        {
            SaveSettings();
            AssemblyReloadEvents.beforeAssemblyReload -= StopForReload;
            EditorApplication.quitting -= StopForReload;
            StopForReload();
            _launcher?.Dispose();
            _lifetime?.Dispose();
            _lifetime = null;
        }

        private void OnGUI()
        {
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            EditorGUILayout.LabelField("XR AI Studio — AI Service Manager", EditorStyles.boldLabel);
            EditorGUILayout.LabelField($"CPU: {SystemInfo.processorType} ({SystemInfo.processorCount} threads)");
            EditorGUILayout.LabelField($"RAM: {SystemInfo.systemMemorySize} MB | GPU: {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsMemorySize} MB)");
            EditorGUILayout.Space();
            EditorGUI.BeginChangeCheck();
            _ollamaUrl = EditorGUILayout.TextField("Ollama URL", _ollamaUrl);
            if (EditorGUI.EndChangeCheck()) SaveSettings();
            if (GUILayout.Button("Discover Installed Ollama Models")) _ = DiscoverModelsAsync();
            EditorGUILayout.HelpBox(_ollamaStatus, MessageType.None);
            foreach (string model in _models) EditorGUILayout.LabelField(model, EditorStyles.miniLabel);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Local Service Bundle", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Select the Services folder from the framework distribution and an isolated Python environment with the selected service dependencies installed. Settings are saved for this Unity project. Managed services stop when this window closes or Unity reloads scripts.", MessageType.Info);
            using (new EditorGUI.DisabledScope(_busy || (_launcher?.IsRunning ?? false)))
            {
                EditorGUI.BeginChangeCheck();
                _serviceRoot = EditorGUILayout.TextField("Services folder", _serviceRoot);
                if (GUILayout.Button("Browse Service Bundle"))
                {
                    string chosen = EditorUtility.OpenFolderPanel("Select framework Services directory", _serviceRoot, string.Empty);
                    if (!string.IsNullOrEmpty(chosen)) _serviceRoot = chosen;
                }
                _python = EditorGUILayout.TextField("Python executable", _python);
                if (GUILayout.Button("Browse Python Executable"))
                {
                    string chosen = EditorUtility.OpenFilePanel("Select isolated Python executable", string.IsNullOrEmpty(_python) ? string.Empty : Path.GetDirectoryName(_python), string.Empty);
                    if (!string.IsNullOrEmpty(chosen)) _python = chosen;
                }
                _kind = (XraiLocalServiceKind)EditorGUILayout.EnumPopup("Service", _kind);
                _port = EditorGUILayout.IntField("Local TCP port", _port);
                if (EditorGUI.EndChangeCheck()) SaveSettings();
                if (GUILayout.Button("Validate Configuration"))
                {
                    try { XraiLocalServiceLauncher.ValidateConfiguration(_python, _serviceRoot, _kind, _port); _status = "Paths and configuration are valid. Start the service to verify dependencies and health."; }
                    catch (Exception ex) { _status = ex.Message; }
                }
                if (GUILayout.Button("Start Service & Verify Health")) _ = StartServiceAsync();
            }
            using (new EditorGUI.DisabledScope(!_busy && !(_launcher?.IsRunning ?? false)))
            {
                if (GUILayout.Button("Stop Managed Service / Cancel Startup"))
                {
                    _lifetime?.Cancel();
                    try { _launcher?.Stop(); _status = "Managed service stopped."; }
                    catch (Exception ex) { _status = "Stop failed: " + ex.Message; }
                }
            }
            EditorGUILayout.HelpBox(_status, MessageType.None);
            if (_launcher?.IsRunning ?? false) EditorGUILayout.LabelField($"Owned PID: {_launcher.ProcessId}");

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Existing Service Connection", EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            _healthUrl = EditorGUILayout.TextField("Health URL", _healthUrl);
            if (EditorGUI.EndChangeCheck()) SaveSettings();
            if (GUILayout.Button("Check Connection")) _ = CheckHealthAsync();
            EditorGUILayout.HelpBox("Use /health rather than the POST-only /stt or /tts endpoints. Core credentials are read from XRAI_SERVICE_TOKEN and vector credentials from XRAI_VECTOR_TOKEN; credentials are never saved in project settings. The legacy local_mcp_vision_server.py is a test fixture and is not offered as a production service.", MessageType.Info);
            EditorGUILayout.EndScrollView();
        }

        private async Task StartServiceAsync()
        {
            _busy = true;
            _lifetime?.Dispose();
            _lifetime = new CancellationTokenSource();
            _status = "Starting service; waiting up to 45 seconds for health...";
            try
            {
                SaveSettings();
                await _launcher.StartAsync(_python, _serviceRoot, _kind, _port, _lifetime.Token);
                _healthUrl = $"http://127.0.0.1:{_port}/health";
                SaveSettings();
                _status = _launcher.LastDiagnostic;
            }
            catch (Exception ex) { _status = ex is OperationCanceledException ? "Startup cancelled or timed out; managed process stopped." : "Startup failed: " + ex.Message; }
            finally { _busy = false; if (this != null) Repaint(); }
        }

        private async Task DiscoverModelsAsync()
        {
            _ollamaStatus = "Checking...";
            try
            {
                string json = await Http.GetStringAsync(_ollamaUrl.TrimEnd('/') + "/api/tags");
                var models = JObject.Parse(json)["models"] as JArray;
                if (models == null) throw new FormatException("Provider response does not contain a models array.");
                _models.Clear();
                foreach (var entry in models)
                {
                    string name = entry["name"]?.ToString();
                    if (!string.IsNullOrWhiteSpace(name)) _models.Add(name);
                }
                _ollamaStatus = $"Connected; {_models.Count} installed model(s). Model task compatibility requires an inference check.";
            }
            catch (Exception ex) { _models.Clear(); _ollamaStatus = "Discovery failed: " + ex.Message; }
            if (this != null) Repaint();
        }

        private async Task CheckHealthAsync()
        {
            try
            {
                if (!Uri.TryCreate(_healthUrl, UriKind.Absolute, out var uri) || (uri.Scheme != "http" && uri.Scheme != "https"))
                    throw new ArgumentException("Enter an absolute HTTP or HTTPS health URL.");
                using (var request = new HttpRequestMessage(HttpMethod.Get, uri))
                {
                    string token = Environment.GetEnvironmentVariable(_kind == XraiLocalServiceKind.Vector ? "XRAI_VECTOR_TOKEN" : _kind == XraiLocalServiceKind.Core ? "XRAI_SERVICE_TOKEN" : "XRAI_UNUSED_TOKEN");
                    if ((_kind == XraiLocalServiceKind.Vector || _kind == XraiLocalServiceKind.Core) && !string.IsNullOrEmpty(token))
                        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
                    using (var response = await Http.SendAsync(request))
                        _status = response.IsSuccessStatusCode && XraiLocalServiceLauncher.IsExpectedHealthResponse(_kind, await response.Content.ReadAsStringAsync())
                            ? $"{_kind} health identity verified. Run an inference request to verify model readiness."
                            : $"Health check failed or service identity mismatched (HTTP {(int)response.StatusCode}). Select the correct service kind.";
                }
            }
            catch (Exception ex) { _status = "Connection failed: " + ex.Message; }
            if (this != null) Repaint();
        }
    }
}
