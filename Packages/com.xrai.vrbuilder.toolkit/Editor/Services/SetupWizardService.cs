using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using VRBuilder.Core;
using VRBuilder.Core.Configuration;
using VRBuilder.Core.Editor;
using VRBuilder.Core.Editor.ProcessAssets;
using XRAI.Toolkit.Runtime;
using XRAI.Toolkit.Runtime.Context;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Providers;
using XRAI.Toolkit.VRBuilder;
using XRAI.Toolkit.VRBuilder.Editor.Workflows;

namespace XRAI.Toolkit.VRBuilder.Editor.Services
{
    public enum WizardProviderChoice
    {
        Mock,
        Rest,
        Custom
    }

    [Serializable]
    public sealed class SetupWizardState
    {
        public WizardProviderChoice ProviderChoice = WizardProviderChoice.Mock;
        public string EndpointUrl = "http://127.0.0.1:8000/api/v1/assistant/query";
        public float TimeoutSeconds = 30f;
        public string BearerEnvVarName = "XRAI_AI_BEARER_TOKEN";
        public string KnowledgeBaseId = "kb-default";
        public bool EnableContextCapture = true;
        public bool EnableKnowledgeGrounding = true;
        public bool EnableActionGuardrails = true;
        public bool EnableObservedStateValidation = true;
        public bool EnableClarification = true;
        public bool EnableVoiceOutput = false;
        public WorkflowTemplateKind TemplateKind = WorkflowTemplateKind.AiGuidedProcedure;
        public string ProcessName = "XRAI_Guided_Demo";
        public string ScenePath = "Assets/XRAI_SampleScenes/XRAI_Wizard_Demo.unity";
        public string TargetObjectId = "equip_panel";
        public string ObservedStateKey = "power";
        public string ObservedStateExpectedValue = "on";
    }

    public sealed class DependencyCheckResult
    {
        public bool UnityCompatible;
        public bool VrBuilderCorePresent;
        public bool ProcessEnginePresent;
        public bool NewtonsoftPresent;
        public string Summary;
    }

    /// <summary>
    /// Guided onboarding service for checking dependencies, validating setup state,
    /// protecting existing configurations, and generating compatible VR Builder scenes & processes.
    /// </summary>
    public static class SetupWizardService
    {
        private const string PrefPrefix = "XRAI.Toolkit.Wizard.";

        public static DependencyCheckResult CheckDependencies()
        {
            bool unityOk = Application.unityVersion.StartsWith("6000.", StringComparison.Ordinal);
            bool vrbOk = typeof(RuntimeConfigurator) != null;
            bool peOk = typeof(global::VRBuilder.Core.Entities.Factories.EntityFactory) != null;
            bool jsonOk = typeof(Newtonsoft.Json.JsonConvert) != null;

            return new DependencyCheckResult
            {
                UnityCompatible = unityOk,
                VrBuilderCorePresent = vrbOk,
                ProcessEnginePresent = peOk,
                NewtonsoftPresent = jsonOk,
                Summary = $"Unity={Application.unityVersion} | VRBuilder={(vrbOk ? "OK" : "Missing")} | ProcessEngine={(peOk ? "OK" : "Missing")} | Newtonsoft={(jsonOk ? "OK" : "Missing")}"
            };
        }

        public static bool ValidateState(SetupWizardState state, out string error)
        {
            if (state == null)
            {
                error = "Wizard state is null.";
                return false;
            }
            if (state.ProviderChoice == WizardProviderChoice.Rest)
            {
                if (string.IsNullOrWhiteSpace(state.EndpointUrl) ||
                    !Uri.TryCreate(state.EndpointUrl, UriKind.Absolute, out Uri uri) ||
                    (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                {
                    error = "REST provider requires a valid http:// or https:// Endpoint URL.";
                    return false;
                }
            }
            if (state.TimeoutSeconds <= 0f)
            {
                error = "Timeout Seconds must be greater than 0.";
                return false;
            }

            var tplCfg = ToTemplateConfig(state);
            return WorkflowTemplateFactory.ValidateConfig(state.TemplateKind, tplCfg, out error);
        }

        public static bool DetectExistingConfiguration(SetupWizardState state, out string details)
        {
            bool hasConfigurator = RuntimeConfigurator.Exists;
            bool hasProcess = !string.IsNullOrWhiteSpace(state?.ProcessName) && ProcessAssetUtils.DoesProcessAssetExist(state.ProcessName);
            bool hasScene = !string.IsNullOrWhiteSpace(state?.ScenePath) && File.Exists(state.ScenePath);

            if (hasConfigurator || hasProcess || hasScene)
            {
                details = $"Existing configuration detected: RuntimeConfigurator={hasConfigurator}, Process='{state?.ProcessName}' exists={hasProcess}, Scene='{state?.ScenePath}' exists={hasScene}.";
                return true;
            }
            details = "No conflicting scene or process configuration detected.";
            return false;
        }

        public static WorkflowTemplateConfig ToTemplateConfig(SetupWizardState s) => new WorkflowTemplateConfig
        {
            ProcessName = s.ProcessName,
            SessionId = "sess-" + (string.IsNullOrWhiteSpace(s.ProcessName) ? "wizard" : s.ProcessName.ToLowerInvariant().Replace(' ', '-')),
            KnowledgeBaseId = s.KnowledgeBaseId,
            Question = $"How do I operate {s.TargetObjectId}?",
            ProposedActionId = "toggle_power",
            TargetObjectId = s.TargetObjectId,
            ObservedStateKey = s.ObservedStateKey,
            ObservedStateExpectedValue = s.ObservedStateExpectedValue,
            EnableClarification = s.EnableClarification,
            EnableVoiceOutput = s.EnableVoiceOutput
        };

        public static void SaveNonSensitivePreferences(SetupWizardState s)
        {
            if (s == null) return;
            EditorPrefs.SetInt(PrefPrefix + "ProviderChoice", (int)s.ProviderChoice);
            EditorPrefs.SetString(PrefPrefix + "EndpointUrl", s.EndpointUrl ?? string.Empty);
            EditorPrefs.SetFloat(PrefPrefix + "TimeoutSeconds", s.TimeoutSeconds);
            EditorPrefs.SetString(PrefPrefix + "BearerEnvVar", s.BearerEnvVarName ?? string.Empty);
            EditorPrefs.SetString(PrefPrefix + "KnowledgeBaseId", s.KnowledgeBaseId ?? string.Empty);
            EditorPrefs.SetString(PrefPrefix + "ProcessName", s.ProcessName ?? string.Empty);
        }

        public static SetupWizardState LoadNonSensitivePreferences()
        {
            var s = new SetupWizardState();
            if (EditorPrefs.HasKey(PrefPrefix + "ProviderChoice"))
            {
                s.ProviderChoice = (WizardProviderChoice)EditorPrefs.GetInt(PrefPrefix + "ProviderChoice", 0);
                s.EndpointUrl = EditorPrefs.GetString(PrefPrefix + "EndpointUrl", s.EndpointUrl);
                s.TimeoutSeconds = EditorPrefs.GetFloat(PrefPrefix + "TimeoutSeconds", s.TimeoutSeconds);
                s.BearerEnvVarName = EditorPrefs.GetString(PrefPrefix + "BearerEnvVar", s.BearerEnvVarName);
                s.KnowledgeBaseId = EditorPrefs.GetString(PrefPrefix + "KnowledgeBaseId", s.KnowledgeBaseId);
                s.ProcessName = EditorPrefs.GetString(PrefPrefix + "ProcessName", s.ProcessName);
            }
            return s;
        }

        public static void ApplyProviderToRuntimeRegistry(SetupWizardState s)
        {
            if (s == null) return;
            if (s.ProviderChoice == WizardProviderChoice.Mock)
            {
                AiToolkitRuntimeRegistry.Provider = new MockAiAssistantProvider();
            }
            else if (s.ProviderChoice == WizardProviderChoice.Rest)
            {
                ICredentialProvider cred = !string.IsNullOrWhiteSpace(s.BearerEnvVarName)
                    ? new EnvironmentCredentialProvider(s.BearerEnvVarName)
                    : null;
                AiToolkitRuntimeRegistry.Provider = new RestAiAssistantProvider(new AiRuntimeConfiguration
                {
                    EndpointUrl = s.EndpointUrl,
                    TimeoutSeconds = s.TimeoutSeconds,
                    KnowledgeBaseId = s.KnowledgeBaseId
                }, cred);
            }
            AiToolkitRuntimeRegistry.ContextProvider = new ContextManager { ApplicationId = s.ProcessName };
        }

        public static bool GenerateSceneAndProcess(SetupWizardState s, bool allowOverwriteExisting, out string message, bool openProcessEditor = false)
        {
            if (!ValidateState(s, out string err))
            {
                message = err;
                return false;
            }

            if (!allowOverwriteExisting && DetectExistingConfiguration(s, out string existingInfo))
            {
                message = existingInfo + " Explicit confirmation is required to overwrite.";
                return false;
            }

            SaveNonSensitivePreferences(s);
            ApplyProviderToRuntimeRegistry(s);

            string dir = Path.GetDirectoryName(s.ScenePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var configGo = new GameObject("PROCESS_CONFIGURATION");
            RuntimeConfigurator configurator = configGo.AddComponent<RuntimeConfigurator>();

            var targetGo = new GameObject(s.TargetObjectId);
            var sem = targetGo.AddComponent<SemanticSceneObject>();
            sem.SemanticId = s.TargetObjectId;
            sem.SetObservedValue(s.ObservedStateKey, "off");
            sem.SetTargetValue(s.ObservedStateKey, s.ObservedStateExpectedValue);

            IProcess proc = WorkflowTemplateFactory.CreateProcess(s.TemplateKind, ToTemplateConfig(s));
            ProcessAssetManager.Save(proc);
            configurator.SetSelectedProcess(ProcessAssetUtils.GetProcessAssetPath(proc.Data.Name));
            EditorUtility.SetDirty(configurator);
            EditorSceneManager.SaveScene(scene, s.ScenePath);
            AssetDatabase.Refresh();

            if (openProcessEditor)
            {
                GlobalEditorHandler.SetCurrentProcess(proc.Data.Name);
                GlobalEditorHandler.StartEditingProcess();
            }

            message = $"Generated scene '{s.ScenePath}' and saved process '{proc.Data.Name}'.";
            return true;
        }
    }
}
