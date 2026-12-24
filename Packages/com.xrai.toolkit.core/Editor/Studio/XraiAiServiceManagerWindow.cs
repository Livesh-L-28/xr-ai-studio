using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace XRAI.Toolkit.Studio.Editor
{
    /// <summary>
    /// Integrated AI Service Manager inside Unity:
    /// - Hardware detection (CPU, RAM, GPU)
    /// - Live Ollama health check & model discovery
    /// - Endpoint configuration & health checks for optional local MCP, Vision, STT, TTS services
    /// </summary>
    public sealed class XraiAiServiceManagerWindow : EditorWindow
    {
        private Vector2 _scroll;
        private string _ollamaUrl = "http://127.0.0.1:11434";
        private string _mcpVisionUrl = "http://127.0.0.1:8765/health";
        private string _sttUrl = "http://127.0.0.1:8000/stt";
        private string _ttsUrl = "http://127.0.0.1:8000/tts";

        private string _ollamaStatus = "Not checked";
        private string _mcpVisionStatus = "Not checked";
        private string _sttStatus = "Not checked";
        private string _ttsStatus = "Not checked";
        private readonly List<string> _discoveredModels = new List<string>();
        private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(4) };
        private Process _managedLocalService;
        private string _portReport = string.Empty;

        [MenuItem("Tools/XR AI Toolkit/AI Service Manager")]
        public static void ShowWindow()
        {
            var win = GetWindow<XraiAiServiceManagerWindow>("AI Service Manager");
            win.minSize = new Vector2(560, 460);
            win.Show();
        }

        private void OnGUI()
        {
            _scroll = EditorGUILayout.BeginScrollView(_scroll);

            EditorGUILayout.LabelField("XR AI Studio 2.0 — AI Service Manager", EditorStyles.boldLabel);
            EditorGUILayout.Space(6);

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Detected Workstation Hardware", EditorStyles.boldLabel);
            EditorGUILayout.LabelField($"CPU: {SystemInfo.processorType} ({SystemInfo.processorCount} threads)");
            EditorGUILayout.LabelField($"RAM: {SystemInfo.systemMemorySize} MB");
            EditorGUILayout.LabelField($"GPU: {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsMemorySize} MB VRAM)");
            EditorGUILayout.LabelField($"Recommended Profile: {GetHardwareRecommendation()}", EditorStyles.miniBoldLabel);
            EditorGUILayout.EndVertical();

            EditorGUILayout.Space(10);

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Ollama (Local LLM & Embeddings)", EditorStyles.boldLabel);
            _ollamaUrl = EditorGUILayout.TextField("Endpoint URL", _ollamaUrl);
            EditorGUILayout.LabelField($"Status: {_ollamaStatus}");
            if (GUILayout.Button("Check Health & Discover Models", GUILayout.Height(24)))
                _ = CheckOllamaAsync();
            if (_discoveredModels.Count > 0)
            {
                EditorGUILayout.LabelField($"Discovered Models ({_discoveredModels.Count}):", EditorStyles.miniBoldLabel);
                foreach (var m in _discoveredModels)
                    EditorGUILayout.LabelField($"• {m}", EditorStyles.miniLabel);
            }
            EditorGUILayout.EndVertical();

            EditorGUILayout.Space(8);

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Optional Local AI Services", EditorStyles.boldLabel);
            DrawServiceRow("MCP & Vision", ref _mcpVisionUrl, ref _mcpVisionStatus);
            DrawServiceRow("STT (Faster Whisper)", ref _sttUrl, ref _sttStatus);
            DrawServiceRow("TTS (Kokoro ONNX)", ref _ttsUrl, ref _ttsStatus);

            EditorGUILayout.Space(6);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Check Ports (11434/8765/8000)"))
                _portReport = CheckPorts(new[] { 11434, 8765, 8000 });
            if (_managedLocalService == null || _managedLocalService.HasExited)
            {
                if (GUILayout.Button("Start Local MCP+Vision"))
                    StartManagedLocalService();
            }
            else
            {
                if (GUILayout.Button("Stop Managed Service"))
                    StopManagedLocalService();
            }
            EditorGUILayout.EndHorizontal();
            if (!string.IsNullOrEmpty(_portReport))
                EditorGUILayout.HelpBox(_portReport, MessageType.Info);
            EditorGUILayout.EndVertical();

            EditorGUILayout.EndScrollView();
        }

        private void DrawServiceRow(string label, ref string url, ref string status)
        {
            EditorGUILayout.LabelField(label, EditorStyles.miniBoldLabel);
            url = EditorGUILayout.TextField("URL", url);
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField($"Status: {status}", EditorStyles.miniLabel);
            if (GUILayout.Button("Ping", GUILayout.Width(64)))
            {
                string target = url;
                _ = PingAsync(target, s =>
                {
                    if (label.StartsWith("MCP")) _mcpVisionStatus = s;
                    else if (label.StartsWith("STT")) _sttStatus = s;
                    else _ttsStatus = s;
                    Repaint();
                });
            }
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.Space(4);
        }

        private async Task CheckOllamaAsync()
        {
            _ollamaStatus = "Checking...";
            Repaint();
            try
            {
                string json = await Http.GetStringAsync(_ollamaUrl.TrimEnd('/') + "/api/tags");
                var obj = JObject.Parse(json);
                _discoveredModels.Clear();
                if (obj["models"] is JArray arr)
                {
                    foreach (var m in arr)
                    {
                        string name = m["name"]?.ToString();
                        if (!string.IsNullOrWhiteSpace(name)) _discoveredModels.Add(name);
                    }
                }
                _ollamaStatus = $"Online ({_discoveredModels.Count} models)";
            }
            catch (Exception ex)
            {
                _discoveredModels.Clear();
                _ollamaStatus = $"Offline ({ex.Message})";
            }
            Repaint();
        }

        private static string GetHardwareRecommendation()
        {
            if (SystemInfo.graphicsMemorySize >= 8000)
                return "GPU Accelerated — llama3.2:3b (Fast) / qwen3:4b (Reasoning) + all-minilm:22m";
            if (SystemInfo.systemMemorySize >= 16000)
                return "Balanced CPU/GPU — llama3.2:3b + all-minilm:22m";
            return "Lightweight CPU — llama3.2:3b (quantized) + lexical/hybrid RAG";
        }

        private static string CheckPorts(int[] ports)
        {
            var active = new HashSet<int>();
            foreach (var ep in IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners())
                active.Add(ep.Port);
            var parts = new List<string>();
            foreach (int p in ports)
                parts.Add($"{p}: {(active.Contains(p) ? "IN USE" : "FREE")}");
            return "TCP Ports — " + string.Join(" | ", parts);
        }

        private void StartManagedLocalService()
        {
            string script = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "..", "Services", "local_mcp_vision_server.py"));
            if (!System.IO.File.Exists(script))
            {
                _mcpVisionStatus = $"Script not found: {script}";
                return;
            }
            var psi = new ProcessStartInfo("python", $"\"{script}\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true
            };
            _managedLocalService = Process.Start(psi);
            _mcpVisionStatus = _managedLocalService != null ? $"Started PID {_managedLocalService.Id}" : "Failed to start";
        }

        private void StopManagedLocalService()
        {
            try
            {
                if (_managedLocalService != null && !_managedLocalService.HasExited)
                    _managedLocalService.Kill();
            }
            catch { }
            finally
            {
                _managedLocalService = null;
                _mcpVisionStatus = "Stopped (managed)";
            }
        }

        private static async Task PingAsync(string url, Action<string> onDone)
        {
            try
            {
                using (var resp = await Http.GetAsync(url))
                    onDone(resp.IsSuccessStatusCode ? $"Online (HTTP {(int)resp.StatusCode})" : $"HTTP {(int)resp.StatusCode}");
            }
            catch (Exception ex)
            {
                onDone($"Offline ({ex.Message})");
            }
        }
    }
}
