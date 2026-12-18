using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using XRAI.Toolkit.Components;
using XRAI.Toolkit.Runtime.Providers;

namespace XRAI.Toolkit.Studio.Editor
{
    public enum DoctorSeverity { Ok, Warning, Error }

    [Serializable]
    public sealed class DoctorCheckItem
    {
        public string Id;
        public string Title;
        public string Detail;
        public DoctorSeverity Severity;
        public bool CanAutoFix;
        public string FixDescription;
    }

    [Serializable]
    public sealed class SharedAiDefaults
    {
        public LlmProviderKind DefaultProvider = LlmProviderKind.Ollama;
        public string DefaultEndpoint = "http://127.0.0.1:11434";
        public string DefaultModel = "qwen3:4b";
        public string DefaultBearerEnvVar = "XRAI_AI_BEARER_TOKEN";
        public List<string> CachedDiscoveredModels = new List<string>();
    }

    public sealed class ProjectDoctorReport
    {
        public string UnityVersion;
        public string ActiveSceneName;
        public bool HasCompileErrors;
        public bool VrBuilderInstalled;
        public bool OllamaReachable;
        public List<string> InstalledOllamaModels = new List<string>();
        public int MicrophoneCount;
        public int ExistingAiComponentCount;
        public List<DoctorCheckItem> Checks = new List<DoctorCheckItem>();
    }

    /// <summary>
    /// Stage 2: Unity Project Doctor & Smart Setup Assistant.
    /// Detects environment/scene issues and offers Undo-aware automatic fixes.
    /// </summary>
    public static class ProjectDoctorService
    {
        public const string SharedDefaultsPath = "ProjectSettings/XRAI_SharedDefaults.json";

        public static SharedAiDefaults LoadSharedDefaults(string path = SharedDefaultsPath)
        {
            if (File.Exists(path))
            {
                try
                {
                    var d = JsonConvert.DeserializeObject<SharedAiDefaults>(File.ReadAllText(path));
                    if (d != null) return d;
                }
                catch { }
            }
            return new SharedAiDefaults();
        }

        public static void SaveSharedDefaults(SharedAiDefaults defaults, string path = SharedDefaultsPath)
        {
            if (defaults == null) throw new ArgumentNullException(nameof(defaults));
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(path, JsonConvert.SerializeObject(defaults, Formatting.Indented));
        }

        public static async Task<ProjectDoctorReport> RunDiagnosticsAsync(SharedAiDefaults defaults = null, CancellationToken ct = default)
        {
            defaults ??= LoadSharedDefaults();
            var report = new ProjectDoctorReport
            {
                UnityVersion = Application.unityVersion,
                ActiveSceneName = SceneManager.GetActiveScene().name,
                HasCompileErrors = EditorUtility.scriptCompilationFailed,
                MicrophoneCount = Microphone.devices != null ? Microphone.devices.Length : 0
            };

#if VR_BUILDER_PRESENT
            report.VrBuilderInstalled = true;
#else
            report.VrBuilderInstalled = false;
#endif

            report.Checks.Add(new DoctorCheckItem
            {
                Id = "unity_compile",
                Title = "Unity & Script Compilation",
                Detail = report.HasCompileErrors ? "Script compilation errors detected." : $"Unity {report.UnityVersion} • 0 compilation errors.",
                Severity = report.HasCompileErrors ? DoctorSeverity.Error : DoctorSeverity.Ok
            });

            // Scene checks (run on Unity main thread before async network I/O)
            Canvas canvas = UnityEngine.Object.FindFirstObjectByType<Canvas>();
            report.Checks.Add(new DoctorCheckItem
            {
                Id = "scene_canvas",
                Title = "Scene UI Canvas",
                Detail = canvas != null ? $"Found Canvas '{canvas.gameObject.name}'." : "No Canvas in active scene (required for Chat, Document, NPC & Voice UI).",
                Severity = canvas != null ? DoctorSeverity.Ok : DoctorSeverity.Warning,
                CanAutoFix = canvas == null,
                FixDescription = "Create ScreenSpaceOverlay Canvas with CanvasScaler & GraphicRaycaster"
            });

            EventSystem es = UnityEngine.Object.FindFirstObjectByType<EventSystem>();
            report.Checks.Add(new DoctorCheckItem
            {
                Id = "scene_eventsystem",
                Title = "Scene EventSystem",
                Detail = es != null ? $"Found EventSystem '{es.gameObject.name}'." : "No EventSystem in active scene (UI buttons will not respond).",
                Severity = es != null ? DoctorSeverity.Ok : DoctorSeverity.Warning,
                CanAutoFix = es == null,
                FixDescription = "Create EventSystem with StandaloneInputModule"
            });

            Camera cam = Camera.main ?? UnityEngine.Object.FindFirstObjectByType<Camera>();
            report.Checks.Add(new DoctorCheckItem
            {
                Id = "scene_camera",
                Title = "Scene Camera",
                Detail = cam != null ? $"Found Camera '{cam.gameObject.name}'." : "No Camera in active scene.",
                Severity = cam != null ? DoctorSeverity.Ok : DoctorSeverity.Warning,
                CanAutoFix = cam == null,
                FixDescription = "Create Main Camera with AudioListener"
            });

            AudioSource audio = UnityEngine.Object.FindFirstObjectByType<AudioSource>();
            report.Checks.Add(new DoctorCheckItem
            {
                Id = "scene_audio",
                Title = "Scene AudioSource",
                Detail = audio != null ? $"Found AudioSource on '{audio.gameObject.name}'." : "No AudioSource in active scene (optional; auto-created for Voice Assistant).",
                Severity = audio != null ? DoctorSeverity.Ok : DoctorSeverity.Warning,
                CanAutoFix = audio == null,
                FixDescription = "Create XRAI_AudioSource GameObject"
            });

            report.Checks.Add(new DoctorCheckItem
            {
                Id = "microphone",
                Title = "Microphone Devices",
                Detail = report.MicrophoneCount > 0 ? $"Detected {report.MicrophoneCount} microphone(s)." : "No OS microphone detected (Voice STT requires a mic or WAV test input).",
                Severity = report.MicrophoneCount > 0 ? DoctorSeverity.Ok : DoctorSeverity.Warning
            });

            AiAssistantComponent[] aiComps = UnityEngine.Object.FindObjectsByType<AiAssistantComponent>(FindObjectsSortMode.None);
            report.ExistingAiComponentCount = aiComps.Length;
            report.Checks.Add(new DoctorCheckItem
            {
                Id = "vrb_compat",
                Title = "VR Builder Compatibility",
                Detail = report.VrBuilderInstalled ? "VR Builder 5.9.0 detected (VR Training template enabled)." : "Standalone Unity mode (VR Builder not installed; VR Training process gen disabled).",
                Severity = report.VrBuilderInstalled ? DoctorSeverity.Ok : DoctorSeverity.Warning
            });

            // Ollama connectivity & models (ConfigureAwait(false) avoids main-thread deadlock if awaited synchronously)
            var ollama = new OllamaLlmProvider(new LlmGenerationOptions { EndpointUrl = defaults.DefaultEndpoint, TimeoutSeconds = 4f });
            LlmModelDiscoveryResult disc = await ollama.DiscoverModelsAsync(ct).ConfigureAwait(false);
            report.OllamaReachable = disc.Success;
            if (disc.Success && disc.Models.Count > 0)
            {
                report.InstalledOllamaModels.AddRange(disc.Models);
                defaults.CachedDiscoveredModels = new List<string>(disc.Models);
                if (!disc.Models.Contains(defaults.DefaultModel)) defaults.DefaultModel = disc.Models[0];
                SaveSharedDefaults(defaults);
            }
            report.Checks.Add(new DoctorCheckItem
            {
                Id = "ai_provider",
                Title = "Default AI Provider (Ollama)",
                Detail = disc.Success
                    ? $"Connected ({disc.Models.Count} model(s): {string.Join(", ", disc.Models)})."
                    : $"Local Ollama not reachable ({disc.ErrorMessage}). You can start Ollama or use Mock / OpenAI-Compatible / REST.",
                Severity = disc.Success ? DoctorSeverity.Ok : DoctorSeverity.Warning
            });

            return report;
        }

        public static List<string> ApplySafeFixes(ProjectDoctorReport report)
        {
            var applied = new List<string>();
            if (report == null) return applied;

            foreach (DoctorCheckItem item in report.Checks)
            {
                if (!item.CanAutoFix) continue;
                switch (item.Id)
                {
                    case "scene_canvas":
                        if (UnityEngine.Object.FindFirstObjectByType<Canvas>() == null)
                        {
                            var go = new GameObject("XRAI_Canvas");
                            Undo.RegisterCreatedObjectUndo(go, "Project Doctor: Create Canvas");
                            var c = go.AddComponent<Canvas>();
                            c.renderMode = RenderMode.ScreenSpaceOverlay;
                            go.AddComponent<CanvasScaler>();
                            go.AddComponent<GraphicRaycaster>();
                            applied.Add("Created XRAI_Canvas");
                        }
                        break;
                    case "scene_eventsystem":
                        if (UnityEngine.Object.FindFirstObjectByType<EventSystem>() == null)
                        {
                            var go = new GameObject("EventSystem");
                            Undo.RegisterCreatedObjectUndo(go, "Project Doctor: Create EventSystem");
                            go.AddComponent<EventSystem>();
                            go.AddComponent<StandaloneInputModule>();
                            applied.Add("Created EventSystem");
                        }
                        break;
                    case "scene_camera":
                        if (UnityEngine.Object.FindFirstObjectByType<Camera>() == null)
                        {
                            var go = new GameObject("Main Camera");
                            go.tag = "MainCamera";
                            Undo.RegisterCreatedObjectUndo(go, "Project Doctor: Create Main Camera");
                            go.AddComponent<Camera>();
                            go.AddComponent<AudioListener>();
                            applied.Add("Created Main Camera");
                        }
                        break;
                    case "scene_audio":
                        if (UnityEngine.Object.FindFirstObjectByType<AudioSource>() == null)
                        {
                            var go = new GameObject("XRAI_AudioSource");
                            Undo.RegisterCreatedObjectUndo(go, "Project Doctor: Create AudioSource");
                            go.AddComponent<AudioSource>();
                            applied.Add("Created XRAI_AudioSource");
                        }
                        break;
                }
            }
            return applied;
        }
    }
}
