using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using VRBuilder.Core.Configuration;
using XRAI.Toolkit.Components;
using XRAI.Toolkit.Runtime.Context;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Providers;
using XRAI.Toolkit.Studio.Editor;
using XRAI.Toolkit.VRBuilder.Editor.Workflows;

namespace XRAI.Toolkit.Tests.EditMode
{
    public class ToolkitPhase16AcceptanceTests
    {
        [Test]
        public void ProjectDoctor_DetectsMissingSceneObjectsAndAppliesUndoableFixes()
        {
            Scene s = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Assert.IsTrue(s.IsValid());

            ProjectDoctorReport rep = ProjectDoctorService.RunDiagnosticsAsync().GetAwaiter().GetResult();
            Assert.IsNotNull(rep);
            Assert.IsTrue(rep.Checks.Exists(c => c.Id == "scene_canvas" && c.CanAutoFix));
            Assert.IsTrue(rep.Checks.Exists(c => c.Id == "scene_eventsystem" && c.CanAutoFix));

            List<string> fixes = ProjectDoctorService.ApplySafeFixes(rep);
            Assert.GreaterOrEqual(fixes.Count, 3);
            Assert.IsNotNull(UnityEngine.Object.FindFirstObjectByType<Canvas>());
            Assert.IsNotNull(UnityEngine.Object.FindFirstObjectByType<EventSystem>());
            Assert.IsNotNull(UnityEngine.Object.FindFirstObjectByType<AudioSource>());
        }

        [Test]
        public void TemplateReadiness_BlocksIncompleteMandatoryConfig()
        {
            var doc = AiApplicationStore.CreateFromTemplate(ApplicationTemplateKind.DocumentAssistant);
            Assert.IsFalse(AiApplicationStore.ValidateTemplateReadiness(doc, out List<string> mDoc));
            Assert.Greater(mDoc.Count, 0);

            var ctx = AiApplicationStore.CreateFromTemplate(ApplicationTemplateKind.ContextAwareAssistant);
            Assert.IsFalse(AiApplicationStore.ValidateTemplateReadiness(ctx, out _));

            var vox = AiApplicationStore.CreateFromTemplate(ApplicationTemplateKind.VoiceAssistant);
            Assert.IsFalse(AiApplicationStore.ValidateTemplateReadiness(vox, out _));

            var vr = AiApplicationStore.CreateFromTemplate(ApplicationTemplateKind.VrTrainingAssistant);
            Assert.IsFalse(AiApplicationStore.ValidateTemplateReadiness(vr, out _));

            var chat = AiApplicationStore.CreateFromTemplate(ApplicationTemplateKind.AiChatbot);
            Assert.IsTrue(AiApplicationStore.ValidateTemplateReadiness(chat, out _));
        }

        [Test]
        public void TemplateGeneration_AllSixTemplates_WireSerializedReferencesCorrectly()
        {
            EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var bundle = new AiApplicationBundle();

            // 1. AI Chatbot
            var chat = AiApplicationStore.CreateFromTemplate(ApplicationTemplateKind.AiChatbot, "P16_Chat");
            chat.ProviderKind = LlmProviderKind.Mock;
            GameObject chatGo = AiApplicationGenerator.GenerateIntoActiveScene(chat, bundle);
            var chatUi = chatGo.GetComponent<AiChatUiComponent>();
            Assert.IsNotNull(chatUi);
            Assert.IsNotNull(new SerializedObject(chatUi).FindProperty("assistant").objectReferenceValue);
            Assert.IsNotNull(new SerializedObject(chatUi).FindProperty("questionInput").objectReferenceValue);
            Assert.IsNotNull(new SerializedObject(chatUi).FindProperty("responseText").objectReferenceValue);

            // 2. Document Assistant
            var doc = AiApplicationStore.CreateFromTemplate(ApplicationTemplateKind.DocumentAssistant, "P16_Doc");
            doc.ProviderKind = LlmProviderKind.Mock;
            GameObject docGo = AiApplicationGenerator.GenerateIntoActiveScene(doc, bundle);
            var kb = docGo.GetComponent<AiKnowledgeAssistantComponent>();
            Assert.IsNotNull(kb);
            Assert.IsNotNull(new SerializedObject(kb).FindProperty("assistant").objectReferenceValue);

            // 3. Context-Aware Assistant
            var ctx = AiApplicationStore.CreateFromTemplate(ApplicationTemplateKind.ContextAwareAssistant, "P16_Ctx");
            ctx.ProviderKind = LlmProviderKind.Mock;
            GameObject ctxGo = AiApplicationGenerator.GenerateIntoActiveScene(ctx, bundle);
            var objAssist = ctxGo.GetComponent<AiObjectAssistantComponent>();
            Assert.IsNotNull(objAssist);
            Assert.IsNotNull(new SerializedObject(objAssist).FindProperty("targetObserver").objectReferenceValue);
            Assert.IsNotNull(new SerializedObject(objAssist).FindProperty("assistant").objectReferenceValue);

            // 4. Intelligent NPC
            var npcApp = AiApplicationStore.CreateFromTemplate(ApplicationTemplateKind.IntelligentNpc, "P16_Npc");
            npcApp.ProviderKind = LlmProviderKind.Ollama;
            GameObject npcGo = AiApplicationGenerator.GenerateIntoActiveScene(npcApp, bundle);
            var npc = npcGo.GetComponent<AiNpcControllerComponent>();
            Assert.IsNotNull(npc);
            Assert.IsNotNull(new SerializedObject(npc).FindProperty("assistant").objectReferenceValue);
            Assert.IsNotNull(new SerializedObject(npc).FindProperty("memory").objectReferenceValue);
            Assert.IsNotNull(new SerializedObject(npc).FindProperty("actionController").objectReferenceValue);

            // 5. Voice Assistant
            var vox = AiApplicationStore.CreateFromTemplate(ApplicationTemplateKind.VoiceAssistant, "P16_Voice");
            vox.ProviderKind = LlmProviderKind.Mock;
            GameObject voxGo = AiApplicationGenerator.GenerateIntoActiveScene(vox, bundle);
            var vOut = voxGo.GetComponent<AiVoiceOutputComponent>();
            Assert.IsNotNull(vOut);
            Assert.IsNotNull(new SerializedObject(vOut).FindProperty("audioSource").objectReferenceValue);

            // 6. VR Training Assistant
            var vr = AiApplicationStore.CreateFromTemplate(ApplicationTemplateKind.VrTrainingAssistant, "P16_VrTrain");
            vr.ProviderKind = LlmProviderKind.Mock;
            vr.AllowedActions.Add("close_panel");
            vr.TrainingProcedureName = "P16_Test_VR_Process";
            AiApplicationStore.VrBuilderProcessGeneratorHook = VrTrainingProcessHookRegistrar.GenerateVrBuilderProcess;
            GameObject vrGo = AiApplicationGenerator.GenerateIntoActiveScene(vr, bundle);
            Assert.IsNotNull(vrGo.GetComponent<AiEvaluatorComponent>());
            Assert.IsNotNull(UnityEngine.Object.FindFirstObjectByType<RuntimeConfigurator>());
        }

        [Test]
        public void AiNpcController_TalkToNpc_PreservesConfiguredProvider()
        {
            var go = new GameObject("P16_NpcProviderTest");
            try
            {
                var assistant = go.AddComponent<AiAssistantComponent>();
                assistant.ConfigureProvider(LlmProviderKind.Ollama, "http://127.0.0.1:11434", "qwen3:4b", "Base");
                var npc = go.AddComponent<AiNpcControllerComponent>();
                var soNpc = new SerializedObject(npc);
                soNpc.FindProperty("assistant").objectReferenceValue = assistant;
                soNpc.ApplyModifiedPropertiesWithoutUndo();

                npc.TalkToNpc("Hello");

                var soAssist = new SerializedObject(assistant);
                Assert.AreEqual((int)LlmProviderKind.Ollama, soAssist.FindProperty("providerKind").enumValueIndex);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void AiEvaluatorComponent_DefaultsToEmptyAllowedActionsAndTargets()
        {
            var go = new GameObject("P16_EvalDefaultTest");
            try
            {
                var eval = go.AddComponent<AiEvaluatorComponent>();
                var so = new SerializedObject(eval);
                Assert.AreEqual(0, so.FindProperty("allowedActions").arraySize);
                Assert.AreEqual(0, so.FindProperty("allowedTargets").arraySize);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void ContextMutation_ChangesOutgoingSnapshot()
        {
            EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var go = new GameObject("Valve_01");
            var obs = go.AddComponent<AiSceneObserverComponent>();
            string scope = ContextManager.GetSceneScopeKey(go.scene);
            ContextManager.RegisterObject(new SemanticObjectDescriptor
            {
                ObjectId = obs.ObjectId,
                ScopeKey = scope,
                ObjectType = "valve",
                ObservedState = new Dictionary<string, string> { { "pressure", "normal" } }
            }, allowOverwrite: true);

            var cm = new ContextManager { SelectedTargetId = obs.ObjectId };
            XrContextSnapshot snap1 = cm.CaptureContext("sess-ctx", "CtxApp", "step1");
            Assert.AreEqual("normal", snap1.Properties[$"observed:{obs.ObjectId}.pressure"]);

            obs.SetObservedValue("pressure", "high");
            XrContextSnapshot snap2 = cm.CaptureContext("sess-ctx", "CtxApp", "step1");
            Assert.AreEqual("high", snap2.Properties[$"observed:{obs.ObjectId}.pressure"]);
        }
    }
}
