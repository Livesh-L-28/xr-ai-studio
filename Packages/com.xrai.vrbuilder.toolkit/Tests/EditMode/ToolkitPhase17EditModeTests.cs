using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using XRAI.Toolkit.Components;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Providers;
using XRAI.Toolkit.Studio.Editor;

namespace XRAI.Toolkit.Tests.EditMode
{
    public class ToolkitPhase17EditModeTests
    {
        [Test]
        public void CoreResourceProfileStore_CreateDuplicateDefaultAndDeleteProtection_Works()
        {
            string tmp = Path.Combine(Path.GetTempPath(), $"xrai_core_prof_{Guid.NewGuid():N}.json");
            try
            {
                CoreResourceProfileBundle bundle = CoreResourceProfileStore.CreateDefaultBundle();
                ModelResourceProfile copy = CoreResourceProfileStore.DuplicateModelProfile(bundle, bundle.Models[0]);
                CoreResourceProfileStore.SetDefaultModelProfile(bundle, copy.ProfileId);
                Assert.IsTrue(copy.IsDefault);

                var apps = new AiApplicationBundle();
                AiApplicationDefinition app = AiApplicationStore.CreateFromTemplate(ApplicationTemplateKind.AiChatbot, "AppUsingCopy", apps);
                app.ModelProfileId = copy.ProfileId;
                apps.Applications.Add(app);

                Assert.IsFalse(CoreResourceProfileStore.TryDeleteModelProfile(bundle, copy.ProfileId, apps, out string err));
                Assert.IsTrue(err.Contains("AppUsingCopy"));

                CoreResourceProfileStore.Save(bundle, tmp);
                CoreResourceProfileBundle reloaded = CoreResourceProfileStore.Load(tmp);
                Assert.AreEqual(bundle.Models.Count, reloaded.Models.Count);
            }
            finally
            {
                if (File.Exists(tmp)) File.Delete(tmp);
            }
        }

        [Test]
        public void ApplicationManagement_UniqueDefaultNamesAndIdempotentRegeneration_Works()
        {
            EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var bundle = new AiApplicationBundle();

            AiApplicationDefinition app1 = AiApplicationStore.CreateFromTemplate(ApplicationTemplateKind.AiChatbot, existingBundle: bundle);
            bundle.Applications.Add(app1);
            AiApplicationDefinition app2 = AiApplicationStore.CreateFromTemplate(ApplicationTemplateKind.AiChatbot, existingBundle: bundle);
            bundle.Applications.Add(app2);

            Assert.AreNotEqual(app1.Name, app2.Name);
            Assert.AreEqual("AI Chat Assistant", app1.Name);
            Assert.AreEqual("AI Chat Assistant 2", app2.Name);

            app1.ProviderKind = LlmProviderKind.Mock;
            AiApplicationGenerator.GenerateIntoActiveScene(app1, bundle);
            AiApplicationGenerator.GenerateIntoActiveScene(app1, bundle);

            GameObject panel = GameObject.Find($"{app1.BoundGameObjectName}_UI");
            Assert.IsNotNull(panel);
            Button sendBtn = panel.transform.Find("SendButton").GetComponent<Button>();
            Assert.AreEqual(1, sendBtn.onClick.GetPersistentEventCount());
        }

        [Test]
        public void VerificationStaleness_EditingConfigMarksPassedChecksStale()
        {
            AiApplicationDefinition app = AiApplicationStore.CreateFromTemplate(ApplicationTemplateKind.AiChatbot);
            app.Verification.Level2Provider = VerificationLevelStatus.Passed;
            app.Verification.Level3Functional = VerificationLevelStatus.Passed;
            app.Verification.MarkStale();

            Assert.AreEqual(VerificationLevelStatus.StaleRetestRequired, app.Verification.Level2Provider);
            Assert.AreEqual(VerificationLevelStatus.StaleRetestRequired, app.Verification.Level3Functional);
        }

        [Test]
        public void VisualVrTrainingSteps_SyncWithoutHardcodedEquipmentDefaults()
        {
            EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            AiApplicationDefinition vr = AiApplicationStore.CreateFromTemplate(ApplicationTemplateKind.VrTrainingAssistant, "CustomProcedure");
            Assert.AreEqual(0, vr.AllowedActions.Count);
            Assert.IsTrue(string.IsNullOrEmpty(vr.ExpectedObservedStateKey));

            vr.TrainingSteps.Add(new VrTrainingStepSpec
            {
                StepTitle = "Inspect Valve",
                TargetObjectName = "MainValve",
                ApprovedInteractionId = "turn_valve",
                ExpectedObservedKey = "valve_state",
                ExpectedObservedValue = "open"
            });

            var bundle = new AiApplicationBundle();
            vr.ProviderKind = LlmProviderKind.Mock;
            AiApplicationGenerator.GenerateIntoActiveScene(vr, bundle);

            Assert.IsTrue(vr.AllowedActions.Contains("turn_valve"));
            Assert.IsTrue(vr.AllowedTargetObjects.Contains("MainValve"));
            Assert.AreEqual("valve_state", vr.ExpectedObservedStateKey);
        }

        [Test]
        public void FiveLevelApplicationCheck_BlocksIncompleteAndPassesValidMockApp()
        {
            var doc = AiApplicationStore.CreateFromTemplate(ApplicationTemplateKind.DocumentAssistant);
            string blockedMsg = XraiSpecializedTemplateViews.RunFiveLevelApplicationCheckAsync(doc, new List<KnowledgeEvidence>()).GetAwaiter().GetResult();
            Assert.AreEqual(VerificationLevelStatus.Failed, doc.Verification.Level1Config);
            Assert.AreEqual(VerificationLevelStatus.Blocked, doc.Verification.Level3Functional);
            Assert.IsTrue(blockedMsg.Contains("Blocked"));

            var chat = AiApplicationStore.CreateFromTemplate(ApplicationTemplateKind.AiChatbot);
            chat.ProviderKind = LlmProviderKind.Mock;
            XraiSpecializedTemplateViews.RunFiveLevelApplicationCheckAsync(chat, new List<KnowledgeEvidence>()).GetAwaiter().GetResult();
            Assert.AreEqual(VerificationLevelStatus.Passed, chat.Verification.Level1Config);
            Assert.AreEqual(VerificationLevelStatus.Passed, chat.Verification.Level2Provider);
            Assert.AreEqual(VerificationLevelStatus.Passed, chat.Verification.Level3Functional);
        }
    }
}
