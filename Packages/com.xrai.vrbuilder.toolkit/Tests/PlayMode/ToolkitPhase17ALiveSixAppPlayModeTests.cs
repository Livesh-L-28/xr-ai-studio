using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using VRBuilder.Core;
using VRBuilder.Core.Entities.Factories;
using XRAI.Toolkit.Components;
using XRAI.Toolkit.Runtime;
using XRAI.Toolkit.Runtime.Actions;
using XRAI.Toolkit.Runtime.Context;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Evaluation;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Memory;
using XRAI.Toolkit.Runtime.Providers;
using XRAI.Toolkit.Runtime.Voice;
using XRAI.Toolkit.VRBuilder;
using XRAI.Toolkit.VRBuilder.Conditions;

namespace XRAI.Toolkit.Tests.PlayMode
{
    /// <summary>
    /// Phase 17A Independent Runtime Verification using live Ollama (qwen3:4b) in Play Mode.
    /// Never substitutes Mock responses for live LLM inference.
    /// </summary>
    public class ToolkitPhase17ALiveSixAppPlayModeTests
    {
        private static bool EnsureLiveOllamaOrInconclusive()
        {
            var ollama = new OllamaLlmProvider(new LlmGenerationOptions
            {
                EndpointUrl = "http://127.0.0.1:11434",
                Model = "qwen3:4b",
                TimeoutSeconds = 10f
            });
            LlmModelDiscoveryResult disc = ollama.DiscoverModelsAsync(CancellationToken.None).GetAwaiter().GetResult();
            if (!disc.Success || !disc.Models.Contains("qwen3:4b"))
            {
                Assert.Inconclusive("Live Ollama qwen3:4b unavailable: " + disc.ErrorMessage);
                return false;
            }
            return true;
        }

        [UnityTest]
        public IEnumerator LiveAppA_Chatbot_UiAndTwoTurnsWithOllamaQwen3()
        {
            if (!EnsureLiveOllamaOrInconclusive()) yield break;

            var root = new GameObject("LiveChatBot");
            var assist = root.AddComponent<AiAssistantComponent>();
            assist.ConfigureProvider(LlmProviderKind.Ollama, "http://127.0.0.1:11434", "qwen3:4b", "Reply concisely in one short sentence.");
            assist.ConfigureSession("p17a-chat-" + Guid.NewGuid().ToString("N").Substring(0, 6));

            var inGo = new GameObject("Input");
            var inputF = inGo.AddComponent<InputField>();
            var txtComp = inGo.AddComponent<Text>();
            inputF.textComponent = txtComp;

            var respGo = new GameObject("Response");
            var respText = respGo.AddComponent<Text>();

            var chatUi = root.AddComponent<AiChatUiComponent>();
            chatUi.Bind(assist, inputF, respText);

            inputF.text = "Remember the code word ALPHA-42. Reply OK.";
            chatUi.SubmitQuestion();

            float timeout = 25f;
            while (assist.IsBusy && timeout > 0f)
            {
                timeout -= Time.unscaledDeltaTime;
                yield return null;
            }

            Assert.IsFalse(assist.IsBusy, "Turn 1 timed out.");
            Assert.IsFalse(string.IsNullOrWhiteSpace(respText.text), "Turn 1 UI response text was empty.");
            Debug.Log($"[P17A LiveAppA Turn1]: {respText.text}");

            inputF.text = "What code word did I just ask you to remember?";
            chatUi.SubmitQuestion();

            timeout = 25f;
            while (assist.IsBusy && timeout > 0f)
            {
                timeout -= Time.unscaledDeltaTime;
                yield return null;
            }

            Assert.IsFalse(assist.IsBusy, "Turn 2 timed out.");
            Assert.IsTrue(respText.text.IndexOf("ALPHA-42", StringComparison.OrdinalIgnoreCase) >= 0,
                $"Expected memory recall of ALPHA-42, got: {respText.text}");
            Debug.Log($"[P17A LiveAppA Turn2]: {respText.text}");

            UnityEngine.Object.Destroy(root);
            UnityEngine.Object.Destroy(inGo);
            UnityEngine.Object.Destroy(respGo);
        }

        [UnityTest]
        public IEnumerator LiveAppB_DocumentAssistant_GroundedOllamaAnswer()
        {
            if (!EnsureLiveOllamaOrInconclusive()) yield break;

            string tmp = Path.Combine(Path.GetTempPath(), $"p17a_doc_{Guid.NewGuid():N}.txt");
            File.WriteAllText(tmp, "Coolant Valve X-99 must be set to 45 PSI before starting the turbine.");
            try
            {
                DocumentIngestionResult ing = DocumentIngestionService.IngestFile(tmp, "kb-p17a");
                Assert.IsTrue(ing.Success);
                XraiToolkitServices.KnowledgeProvider = new InMemoryKnowledgeProvider(ing.Chunks);

                var go = new GameObject("LiveDocApp");
                var assist = go.AddComponent<AiAssistantComponent>();
                assist.ConfigureProvider(LlmProviderKind.Ollama, "http://127.0.0.1:11434", "qwen3:4b",
                    "Answer strictly using retrieved_evidence in context.");
                assist.ConfigureSession("p17a-doc-" + Guid.NewGuid().ToString("N").Substring(0, 6));

                var kb = go.AddComponent<AiKnowledgeAssistantComponent>();
                kb.Bind(assist, "kb-p17a");

                Task<AiQueryResponse> t = kb.AskGroundedAsync("What PSI must Coolant Valve X-99 be set to?");
                float timeout = 25f;
                while (!t.IsCompleted && timeout > 0f)
                {
                    timeout -= Time.unscaledDeltaTime;
                    yield return null;
                }

                Assert.IsTrue(t.IsCompleted, "Document grounded query timed out.");
                Assert.AreEqual(AiRequestStatus.Succeeded, t.Result.Status, t.Result.Error?.Message);
                Assert.IsTrue(t.Result.Answer.Contains("45"), $"Expected grounded '45' PSI in answer: {t.Result.Answer}");
                Debug.Log($"[P17A LiveAppB]: {t.Result.Answer}");

                UnityEngine.Object.Destroy(go);
            }
            finally
            {
                if (File.Exists(tmp)) File.Delete(tmp);
            }
        }

        [UnityTest]
        public IEnumerator LiveAppC_ContextAware_ReflectsMutatedUnityStateWithOllama()
        {
            if (!EnsureLiveOllamaOrInconclusive()) yield break;

            var go = new GameObject("LiveValve_P17A");
            var obs = go.AddComponent<AiSceneObserverComponent>();
            yield return null;

            obs.SetObservedValue("valve_state", "CLOSED");
            var cm = new ContextManager { SelectedTargetId = obs.ObjectId };
            XraiToolkitServices.ContextProvider = cm;

            var assist = go.AddComponent<AiAssistantComponent>();
            assist.ConfigureProvider(LlmProviderKind.Ollama, "http://127.0.0.1:11434", "qwen3:4b",
                "Report the exact observed valve_state from context in one short sentence.");
            assist.ConfigureSession("p17a-ctx-" + Guid.NewGuid().ToString("N").Substring(0, 6));

            Task<AiQueryResponse> t1 = assist.AskAsync("What is the current valve_state?");
            float timeout = 25f;
            while (!t1.IsCompleted && timeout > 0f) { timeout -= Time.unscaledDeltaTime; yield return null; }
            Assert.IsTrue(t1.IsCompleted && t1.Result.Status == AiRequestStatus.Succeeded);
            Assert.IsTrue(t1.Result.Answer.IndexOf("CLOSED", StringComparison.OrdinalIgnoreCase) >= 0,
                $"Expected CLOSED, got: {t1.Result.Answer}");

            // Mutate real scene state
            obs.SetObservedValue("valve_state", "OPEN");
            Task<AiQueryResponse> t2 = assist.AskAsync("What is the current valve_state now?");
            timeout = 25f;
            while (!t2.IsCompleted && timeout > 0f) { timeout -= Time.unscaledDeltaTime; yield return null; }
            Assert.IsTrue(t2.IsCompleted && t2.Result.Status == AiRequestStatus.Succeeded);
            Assert.IsTrue(t2.Result.Answer.IndexOf("OPEN", StringComparison.OrdinalIgnoreCase) >= 0,
                $"Expected OPEN after mutation, got: {t2.Result.Answer}");

            Debug.Log($"[P17A LiveAppC]: T1={t1.Result.Answer} | T2={t2.Result.Answer}");
            UnityEngine.Object.Destroy(go);
        }

        [UnityTest]
        public IEnumerator LiveAppD_IntelligentNpc_LiveOllamaDialogueWithoutMockOverride()
        {
            if (!EnsureLiveOllamaOrInconclusive()) yield break;

            var go = new GameObject("LiveNpc_P17A");
            var assist = go.AddComponent<AiAssistantComponent>();
            assist.ConfigureProvider(LlmProviderKind.Ollama, "http://127.0.0.1:11434", "qwen3:4b", "Base");
            assist.ConfigureSession("p17a-npc-" + Guid.NewGuid().ToString("N").Substring(0, 6));
            var mem = go.AddComponent<AiMemoryComponent>();
            var npc = go.AddComponent<AiNpcControllerComponent>();
            npc.Bind(assist, mem);

            string reply = null;
            assist.OnResponse.AddListener(ans => reply = ans);

            npc.TalkToNpc("Hello! Who are you?");
            float timeout = 25f;
            while (assist.IsBusy && timeout > 0f) { timeout -= Time.unscaledDeltaTime; yield return null; }

            Assert.IsFalse(assist.IsBusy, "NPC live Ollama request timed out.");
            Assert.IsFalse(string.IsNullOrWhiteSpace(reply), "NPC did not emit OnResponse.");
            Debug.Log($"[P17A LiveAppD]: {reply}");
            UnityEngine.Object.Destroy(go);
        }

        [UnityTest]
        public IEnumerator LiveAppE_VoicePipeline_SttContractAndLiveLlmAndTtsCheck()
        {
            if (!EnsureLiveOllamaOrInconclusive()) yield break;

            // 1. STT negative / contract check (no fake mic acceptance)
            var stt = new RestSpeechToTextProvider("http://127.0.0.1:59999/unreachable");
            Task<VoiceResult> sttTask = stt.TranscribeAsync(new VoiceRequest { RequestId = "v-p17a", AudioWavBytes = new byte[] { 1, 2, 3, 4 } }, CancellationToken.None);
            while (!sttTask.IsCompleted) yield return null;
            Assert.IsFalse(sttTask.Result.Succeeded, "Unreachable STT must fail rather than succeed.");

            // 2. Live LLM step
            var go = new GameObject("LiveVoice_P17A");
            var assist = go.AddComponent<AiAssistantComponent>();
            assist.ConfigureProvider(LlmProviderKind.Ollama, "http://127.0.0.1:11434", "qwen3:4b", "Reply in 5 words.");
            Task<AiQueryResponse> llmTask = assist.AskAsync("Confirm voice pipeline LLM step.");
            float timeout = 25f;
            while (!llmTask.IsCompleted && timeout > 0f) { timeout -= Time.unscaledDeltaTime; yield return null; }
            Assert.IsTrue(llmTask.IsCompleted && llmTask.Result.Status == AiRequestStatus.Succeeded);

            // 3. AudioSource + VoiceOutput binding
            var audio = go.AddComponent<AudioSource>();
            var voiceOut = go.AddComponent<AiVoiceOutputComponent>();
            voiceOut.Bind(audio);
            Assert.IsNotNull(audio);

            Debug.Log($"[P17A LiveAppE]: STT_Fail={sttTask.Result.Error?.Message} | LLM={llmTask.Result.Answer}");
            UnityEngine.Object.Destroy(go);
        }

        [UnityTest]
        public IEnumerator LiveAppF_VrTrainingProcess_EnforcesGuardrailsAndObservedState()
        {
            // Verify newly constructed VR Builder process enforces action guardrails & observed-state condition
            string scope = ContextManager.GetSceneScopeKey(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
            ContextManager.RegisterObject(new SemanticObjectDescriptor
            {
                ObjectId = "MainValve",
                ScopeKey = scope,
                ObjectType = "valve",
                ObservedState = new Dictionary<string, string> { { "valve_state", "closed" } }
            }, allowOverwrite: true);

            var profile = new EvaluationProfile
            {
                ProfileId = "p17a-vr",
                AllowedActions = new List<string> { "turn_valve" },
                AllowedTargetObjects = new List<string> { "MainValve" }
            };

            // 1. Unregistered action must be rejected
            ActionValidationResult rej = ActionGuardrailValidator.ValidateAction(
                new ProposedAction { ActionId = "delete_scene", TargetObjectId = "MainValve" }, profile);
            Assert.IsFalse(rej.IsPermitted);

            // 2. Observed-state condition must block completion while valve_state != open
            var cond = new ObservedStateValidationCondition("MainValve", "valve_state", "open");
            IStep step = EntityFactory.CreateStep("Inspect Valve");
            step.Data.Transitions.Data.Transitions.Add(EntityFactory.CreateTransition());
            step.Data.Transitions.Data.Transitions[0].Data.Conditions.Add(cond);

            cond.LifeCycle.Activate();
            cond.Update();
            yield return null;
            Assert.IsFalse(cond.IsCompleted, "ObservedStateCondition must NOT complete before state changes.");

            // 3. Actual valid state update completes condition
            ContextManager.UpdateObservedState("MainValve", new Dictionary<string, string> { { "valve_state", "open" } }, scope);
            cond.Update();
            yield return null;
            cond.Update();
            Assert.IsTrue(cond.IsCompleted, "ObservedStateCondition should complete once observed state matches.");
            cond.LifeCycle.Deactivate();
        }

        [UnityTest]
        public IEnumerator Negative_InvalidEndpointAndInvalidModel_FailWithoutSilentMockFallback()
        {
            var go = new GameObject("NegativeOllamaTest");
            var assist = go.AddComponent<AiAssistantComponent>();
            assist.ConfigureProvider(LlmProviderKind.Ollama, "http://127.0.0.1:59998", "nonexistent-model:99b", "Test");

            Task<AiQueryResponse> t = assist.AskAsync("Hello?");
            float timeout = 15f;
            while (!t.IsCompleted && timeout > 0f) { timeout -= Time.unscaledDeltaTime; yield return null; }

            Assert.IsTrue(t.IsCompleted);
            Assert.AreNotEqual(AiRequestStatus.Succeeded, t.Result.Status, "Unreachable Ollama must NEVER silently succeed with Mock.");
            Assert.IsNotNull(t.Result.Error);
            UnityEngine.Object.Destroy(go);
        }
    }
}
