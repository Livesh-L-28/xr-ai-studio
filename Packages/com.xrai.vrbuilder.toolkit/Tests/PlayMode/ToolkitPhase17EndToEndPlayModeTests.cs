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

namespace XRAI.Toolkit.Tests.PlayMode
{
    public class ToolkitPhase17EndToEndPlayModeTests
    {
        [UnityTest]
        public IEnumerator AppA_Chatbot_MultiTurnAndSessionIsolation_WorksInPlayMode()
        {
            var go1 = new GameObject("P17_Bot1");
            var go2 = new GameObject("P17_Bot2");
            var a1 = go1.AddComponent<AiAssistantComponent>();
            var a2 = go2.AddComponent<AiAssistantComponent>();
            a1.ConfigureProvider(LlmProviderKind.Mock, modelId: "mock");
            a1.ConfigureSession("p17-sess-1");
            a2.ConfigureProvider(LlmProviderKind.Mock, modelId: "mock");
            a2.ConfigureSession("p17-sess-2");

            Task<AiQueryResponse> t1 = a1.AskAsync("First question");
            while (!t1.IsCompleted) yield return null;
            Assert.AreEqual(AiRequestStatus.Succeeded, t1.Result.Status);

            Task<AiQueryResponse> t2 = a1.AskAsync("Follow-up question");
            while (!t2.IsCompleted) yield return null;
            Assert.AreEqual(AiRequestStatus.Succeeded, t2.Result.Status);

            Assert.GreaterOrEqual(SessionMemoryStore.GetTurns("p17-sess-1").Count, 2);
            Assert.AreEqual(0, SessionMemoryStore.GetTurns("p17-sess-2").Count);

            UnityEngine.Object.Destroy(go1);
            UnityEngine.Object.Destroy(go2);
        }

        [UnityTest]
        public IEnumerator AppB_DocumentAssistant_IngestsRetrievesAndRemovesChunks()
        {
            string tmp = Path.Combine(Path.GetTempPath(), $"p17_doc_{Guid.NewGuid():N}.txt");
            File.WriteAllText(tmp, "Emergency shutdown requires pressing the red interlock button twice.");
            try
            {
                DocumentIngestionResult ing = DocumentIngestionService.IngestFile(tmp, "kb-p17");
                Assert.IsTrue(ing.Success);
                XraiToolkitServices.KnowledgeProvider = new InMemoryKnowledgeProvider(ing.Chunks);

                var go = new GameObject("P17_DocApp");
                var assist = go.AddComponent<AiAssistantComponent>();
                assist.ConfigureProvider(LlmProviderKind.Mock, modelId: "mock");
                var kb = go.AddComponent<AiKnowledgeAssistantComponent>();
                kb.ConfigureKnowledgeBase("kb-p17");

                Task<KnowledgeRetrievalResult> rTask = kb.RetrieveAsync("red interlock");
                while (!rTask.IsCompleted) yield return null;
                Assert.Greater(rTask.Result.Evidence.Count, 0);

                // Removing corpus affects subsequent retrieval
                XraiToolkitServices.KnowledgeProvider = new InMemoryKnowledgeProvider(Array.Empty<KnowledgeEvidence>());
                Task<KnowledgeRetrievalResult> rEmpty = kb.RetrieveAsync("red interlock");
                while (!rEmpty.IsCompleted) yield return null;
                Assert.AreEqual(0, rEmpty.Result.Evidence.Count);

                UnityEngine.Object.Destroy(go);
            }
            finally
            {
                if (File.Exists(tmp)) File.Delete(tmp);
            }
        }

        [UnityTest]
        public IEnumerator AppC_ContextAware_MutatingPropertyUpdatesSnapshot()
        {
            var go = new GameObject("P17_Pump");
            var obs = go.AddComponent<AiSceneObserverComponent>();
            yield return null;

            obs.SetObservedValue("rpm", "1200");
            var cm = new ContextManager { SelectedTargetId = obs.ObjectId };
            XrContextSnapshot snap1 = cm.CaptureContext("p17-ctx", "CtxApp", "step1");
            Assert.AreEqual("1200", snap1.Properties[$"observed:{obs.ObjectId}.rpm"]);

            obs.SetObservedValue("rpm", "0");
            XrContextSnapshot snap2 = cm.CaptureContext("p17-ctx", "CtxApp", "step1");
            Assert.AreEqual("0", snap2.Properties[$"observed:{obs.ObjectId}.rpm"]);

            UnityEngine.Object.Destroy(go);
        }

        [UnityTest]
        public IEnumerator AppD_IntelligentNpc_HandlesMissingAnimatorGracefully()
        {
            var go = new GameObject("P17_Npc");
            var assist = go.AddComponent<AiAssistantComponent>();
            assist.ConfigureProvider(LlmProviderKind.Mock, modelId: "mock");
            var npc = go.AddComponent<AiNpcControllerComponent>();

            // Wire via Json/reflection-free SerializedObject not available in PlayMode; verify direct TalkToNpc does not throw
            npc.TalkToNpc("Hello guide");
            yield return null;
            Assert.AreEqual("Guide NPC", npc.NpcName);
            UnityEngine.Object.Destroy(go);
        }

        [UnityTest]
        public IEnumerator AppE_VoiceAndNegativeTests_HandleFailuresAndCancellation()
        {
            // Missing STT URL & empty audio
            var stt = new RestSpeechToTextProvider("not-a-url");
            Task<VoiceResult> v1 = stt.TranscribeAsync(new VoiceRequest { RequestId = "v1" }, CancellationToken.None);
            while (!v1.IsCompleted) yield return null;
            Assert.IsFalse(v1.Result.Succeeded);

            // Unsupported document format & missing file
            Assert.IsFalse(DocumentIngestionService.IngestFile("nonexistent_file.txt").Success);
            string badExt = Path.Combine(Path.GetTempPath(), $"p17_bad_{Guid.NewGuid():N}.exe");
            File.WriteAllText(badExt, "binary");
            Assert.IsFalse(DocumentIngestionService.IngestFile(badExt).Success);
            File.Delete(badExt);

            // Unregistered action rejection
            var reg = new AiActionRegistry();
            AiActionExecutionResult actRes = reg.Execute(new ProposedAction { ActionId = "unregistered_cmd", TargetObjectId = "none" }, new EvaluationProfile());
            Assert.IsFalse(actRes.Executed);
            Assert.IsTrue(actRes.Rejected);
        }
    }
}
