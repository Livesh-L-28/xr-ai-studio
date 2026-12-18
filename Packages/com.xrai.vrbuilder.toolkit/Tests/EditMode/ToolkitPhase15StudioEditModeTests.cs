using System;
using System.IO;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using XRAI.Toolkit.Components;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Providers;
using XRAI.Toolkit.Studio.Editor;

namespace XRAI.Toolkit.Tests.EditMode
{
    public class ToolkitPhase15StudioEditModeTests
    {
        [Test]
        public void AiApplicationStore_CreateFromTemplate_DeniesUnregisteredActionsByDefault()
        {
            AiApplicationDefinition app = AiApplicationStore.CreateFromTemplate(ApplicationTemplateKind.AiChatbot);
            Assert.IsTrue(app.DenyUnregisteredActions);
            Assert.AreEqual(0, app.AllowedActions.Count);
            Assert.AreEqual(0, app.AllowedTargetObjects.Count);
        }

        [Test]
        public void AiApplicationStore_SaveLoadDuplicate_IsolatesSessions()
        {
            string tmp = Path.Combine(Path.GetTempPath(), $"xrai_apps_{Guid.NewGuid():N}.json");
            try
            {
                var bundle = new AiApplicationBundle();
                AiApplicationDefinition app1 = AiApplicationStore.CreateFromTemplate(ApplicationTemplateKind.AiChatbot, "Bot A");
                app1.ProviderKind = LlmProviderKind.Mock;
                app1.Model = "mock";
                bundle.Applications.Add(app1);

                AiApplicationDefinition app2 = AiApplicationStore.Duplicate(bundle, app1);
                Assert.AreNotEqual(app1.ApplicationId, app2.ApplicationId);
                Assert.AreNotEqual(app1.SessionId, app2.SessionId);

                AiApplicationStore.Save(bundle, tmp);
                AiApplicationBundle loaded = AiApplicationStore.Load(tmp);
                Assert.AreEqual(2, loaded.Applications.Count);
            }
            finally
            {
                if (File.Exists(tmp)) File.Delete(tmp);
            }
        }

        [Test]
        public void AiApplicationGenerator_PreviewAndGenerate_CreatesComponentAndDetectsDuplicate()
        {
            string tmp = Path.Combine(Path.GetTempPath(), $"xrai_gen_{Guid.NewGuid():N}.json");
            string goName = "Test_Chatbot_" + Guid.NewGuid().ToString("N").Substring(0, 6);
            GameObject created = null;
            try
            {
                var bundle = new AiApplicationBundle();
                AiApplicationDefinition app = AiApplicationStore.CreateFromTemplate(ApplicationTemplateKind.AiChatbot, goName);
                app.ProviderKind = LlmProviderKind.Mock;
                app.Model = "mock";

                GenerationPreviewReport preview1 = AiApplicationGenerator.PreviewGeneration(app);
                Assert.IsFalse(preview1.HasConflict);

                created = AiApplicationGenerator.GenerateIntoActiveScene(app, bundle);
                Assert.IsNotNull(created);
                Assert.IsNotNull(created.GetComponent<AiAssistantComponent>());
                Assert.IsNotNull(created.GetComponent<AiMemoryComponent>());

                GenerationPreviewReport preview2 = AiApplicationGenerator.PreviewGeneration(app);
                Assert.IsTrue(preview2.HasConflict);
            }
            finally
            {
                if (created != null) UnityEngine.Object.DestroyImmediate(created);
                if (File.Exists(tmp)) File.Delete(tmp);
            }
        }

        [Test]
        public void XraiStudioWindow_OpenAndNavigateAllSections_DoesNotThrow()
        {
            XraiStudioWindow win = Application.isBatchMode
                ? ScriptableObject.CreateInstance<XraiStudioWindow>()
                : EditorWindow.GetWindow<XraiStudioWindow>();
            Assert.IsNotNull(win);
            foreach (StudioSection sec in Enum.GetValues(typeof(StudioSection)))
            {
                win.NavigateTo(sec);
            }
            if (Application.isBatchMode) UnityEngine.Object.DestroyImmediate(win);
            else win.Close();
        }

        [Test]
        public void ToolkitProfileStore_DefaultBundle_HasMockDefaultsAndEmptyActionPermissions()
        {
            var b = XRAI.Toolkit.VRBuilder.Editor.Profiles.ToolkitProfileStore.CreateDefaultBundle();
            var mock = b.LlmProfiles.FirstOrDefault(p => p.ProfileId == "llm-mock");
            Assert.IsNotNull(mock);
            Assert.AreEqual("mock", mock.ProviderMode);
            Assert.AreEqual("mock", mock.Model);
            Assert.AreEqual(0, b.EvaluationProfiles[0].AllowedActions.Count);
            Assert.AreEqual(0, b.EvaluationProfiles[0].AllowedTargetObjects.Count);
        }

        [Test]
        public void VerticalSlice_OllamaDiscoveryAndInference_WorksIfLocalServerAvailable()
        {
            var ollama = new OllamaLlmProvider(new LlmGenerationOptions { EndpointUrl = "http://127.0.0.1:11434", Model = "qwen3:4b", TimeoutSeconds = 15f });
            LlmModelDiscoveryResult disc = ollama.DiscoverModelsAsync(CancellationToken.None).GetAwaiter().GetResult();
            if (!disc.Success)
            {
                Assert.Inconclusive("Local Ollama server not reachable: " + disc.ErrorMessage);
                return;
            }

            Assert.Greater(disc.Models.Count, 0);
            AiApplicationDefinition app = AiApplicationStore.CreateFromTemplate(ApplicationTemplateKind.AiChatbot, "Live Ollama Chatbot");
            app.ProviderKind = LlmProviderKind.Ollama;
            app.Model = disc.Models.Contains("qwen3:4b") ? "qwen3:4b" : disc.Models[0];

            IAiAssistantProvider prov = AiApplicationStore.CreateProviderForApp(app);
            AiQueryResponse resp = prov.QueryAsync(new AiQueryRequest
            {
                RequestId = Guid.NewGuid().ToString("N"),
                SessionId = app.SessionId,
                Question = "Reply with OK.",
                Context = new XrContextSnapshot { SessionId = app.SessionId }
            }, CancellationToken.None).GetAwaiter().GetResult();

            Assert.AreEqual(AiRequestStatus.Succeeded, resp.Status, resp.Error?.Message);
            Assert.IsFalse(string.IsNullOrWhiteSpace(resp.Answer));
        }
    }
}
