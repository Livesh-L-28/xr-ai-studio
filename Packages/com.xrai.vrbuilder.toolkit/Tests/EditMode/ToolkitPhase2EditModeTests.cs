using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using NUnit.Framework;
using VRBuilder.Core;
using VRBuilder.Core.Editor.Configuration;
using VRBuilder.Core.Entities.Factories;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Session;
using XRAI.Toolkit.Runtime.Validation;
using XRAI.Toolkit.VRBuilder.Behaviors;
using XRAI.Toolkit.VRBuilder.Conditions;
using XRAI.Toolkit.VRBuilder.Editor.MenuItems;

namespace XRAI.Toolkit.Tests.EditMode
{
    public class ToolkitPhase2EditModeTests
    {
        [SetUp]
        public void SetUp()
        {
            AiSessionManager.ResetAll();
        }

        [Test]
        public void Request_SerializesRequiredFieldsAndContractVersion()
        {
            var req = new AiQueryRequest
            {
                SessionId = "sess-1",
                ProcessId = "proc-1",
                StepId = "step-1",
                KnowledgeBaseId = "kb-1",
                Question = "What does the mode button do?",
                Context = new XrContextSnapshot { Platform = "VR", SelectedTargetId = "BTN_MODE" }
            };

            string json = JsonConvert.SerializeObject(req);
            Assert.IsTrue(json.Contains("\"contract_version\":\"1.0\""));
            Assert.IsTrue(json.Contains("\"request_id\""));
            Assert.IsTrue(json.Contains("\"question\":\"What does the mode button do?\""));
        }

        [Test]
        public void Response_DeserializesAndValidatesSuccessfully()
        {
            var req = new AiQueryRequest { RequestId = "req-123", Question = "Test?" };
            string json = "{\"contract_version\":\"1.0\",\"request_id\":\"req-123\",\"status\":\"Succeeded\",\"answer\":\"Test answer\",\"citations\":[{\"chunk_id\":\"c1\",\"section_title\":\"Intro\"}],\"verification_status\":\"unverified\",\"backend_verified\":false}";

            var resp = JsonConvert.DeserializeObject<AiQueryResponse>(json);
            ValidationOutcome outcome = AiResponseValidator.Validate(req, resp, isTransportSuccess: true);

            Assert.IsTrue(outcome.IsTransportSuccess);
            Assert.IsTrue(outcome.IsValid);
            Assert.IsFalse(outcome.IsVerifiedAnswer);
        }

        [Test]
        public void Validator_RejectsInvalidJson_MissingFields_AndUnsupportedVersion()
        {
            Assert.Throws<JsonReaderException>(() => JsonConvert.DeserializeObject<AiQueryResponse>("{not valid json"));

            var req = new AiQueryRequest { RequestId = "req-1", Question = "Q?" };
            var missingId = new AiQueryResponse { ContractVersion = "1.0", RequestId = "", Status = AiRequestStatus.Succeeded, Answer = "Hi" };
            Assert.IsFalse(AiResponseValidator.Validate(req, missingId).IsValid);

            var badVersion = new AiQueryResponse { ContractVersion = "9.9", RequestId = "req-1", Status = AiRequestStatus.Succeeded, Answer = "Hi" };
            Assert.IsFalse(AiResponseValidator.Validate(req, badVersion).IsValid);
        }

        [Test]
        public void SessionManager_IsolatesSessionsAndRejectsStaleResponses()
        {
            AiSessionContext s1 = AiSessionManager.BeginSession("procA", "s1");
            AiSessionContext s2 = AiSessionManager.BeginSession("procB", "s2");

            AiSessionManager.BeginRequest(s1.SessionId, "step1", "req-old", new XrContextSnapshot());
            AiSessionManager.BeginRequest(s1.SessionId, "step2", "req-new", new XrContextSnapshot());
            AiSessionManager.BeginRequest(s2.SessionId, "step1", "req-s2", new XrContextSnapshot());

            var staleResp = new AiQueryResponse { RequestId = "req-old", Status = AiRequestStatus.Succeeded, Answer = "Stale" };
            Assert.IsFalse(AiSessionManager.TryCommitResponse("s1", "req-old", staleResp, AiResponseValidator.Validate(new AiQueryRequest { RequestId = "req-old" }, staleResp)));
            Assert.IsFalse(AiSessionManager.TryCommitResponse("s2", "req-new", staleResp, null));

            var freshResp = new AiQueryResponse { RequestId = "req-new", Status = AiRequestStatus.Succeeded, Answer = "Fresh" };
            Assert.IsTrue(AiSessionManager.TryCommitResponse("s1", "req-new", freshResp, AiResponseValidator.Validate(new AiQueryRequest { RequestId = "req-new" }, freshResp)));
            Assert.AreEqual("Fresh", s1.LastResponse.Answer);
            Assert.IsNull(s2.LastResponse);

            AiSessionManager.ResetSession("s1");
            Assert.IsFalse(AiSessionManager.TryGetSession("s1", out _));
        }

        [Test]
        public void MenuItems_AndProcessSerialization_WorkForAskBehaviorAndConditions()
        {
            Assert.AreEqual("XR AI Toolkit/Ask AI Assistant", new AskAiAssistantMenuItem().DisplayedName);
            Assert.AreEqual("XR AI Toolkit/Conditions/AI Response Succeeded", new AiResponseSucceededMenuItem().DisplayedName);
            Assert.AreEqual("XR AI Toolkit/Conditions/AI Response Failed", new AiResponseFailedMenuItem().DisplayedName);
            Assert.AreEqual("XR AI Toolkit/Conditions/AI Clarification Required", new AiClarificationRequiredMenuItem().DisplayedName);

            IProcess process = EntityFactory.CreateProcess("AI Demo Process");
            IStep askStep = EntityFactory.CreateStep("Ask AI");
            askStep.Data.Behaviors.Data.Behaviors.Add(new AskAiAssistantBehavior("How to turn on?", "sess-demo", "kb-demo", "en", 15f, true));

            askStep.Data.Transitions.Data.Transitions.Clear();
            ITransition okTrans = EntityFactory.CreateTransition();
            okTrans.Data.Conditions.Add(new AiResponseSucceededCondition("sess-demo"));
            askStep.Data.Transitions.Data.Transitions.Add(okTrans);

            ITransition failTrans = EntityFactory.CreateTransition();
            failTrans.Data.Conditions.Add(new AiResponseFailedCondition("sess-demo"));
            askStep.Data.Transitions.Data.Transitions.Add(failTrans);

            process.Data.FirstChapter.Data.FirstStep = askStep;
            process.Data.FirstChapter.Data.Steps.Add(askStep);

            byte[] bytes = EditorConfigurator.Instance.Serializer.ProcessToByteArray(process);
            IProcess restored = EditorConfigurator.Instance.Serializer.ProcessFromByteArray(bytes);

            IStep restoredAsk = restored.Data.FirstChapter.Data.Steps.First();
            var beh = restoredAsk.Data.Behaviors.Data.Behaviors.First() as AskAiAssistantBehavior;
            Assert.IsNotNull(beh);
            Assert.AreEqual("How to turn on?", beh.Data.Question);
            Assert.AreEqual("sess-demo", beh.Data.SessionId);
            Assert.AreEqual(2, restoredAsk.Data.Transitions.Data.Transitions.Count);
        }

        [Test]
        public void Conditions_DoNotTriggerOnCancelledOrPendingOrFastForward()
        {
            AiSessionManager.BeginSession("proc", "sess-c");
            AiSessionManager.BeginRequest("sess-c", "step1", "req-c", new XrContextSnapshot());
            AiSessionManager.MarkCancelled("sess-c", "req-c");

            var succ = new AiResponseSucceededCondition("sess-c");
            var fail = new AiResponseFailedCondition("sess-c");

            IStageProcess sProc = succ.GetActiveProcess();
            IStageProcess fProc = fail.GetActiveProcess();
            sProc.Start();
            fProc.Start();

            Assert.IsTrue(sProc.Update().MoveNext());
            Assert.IsTrue(fProc.Update().MoveNext());

            sProc.FastForward();
            fProc.FastForward();
            sProc.End();
            fProc.End();

            Assert.IsFalse(succ.Data.IsCompleted);
            Assert.IsFalse(fail.Data.IsCompleted);
        }

        [Test]
        public void ClarificationRequired_TriggersClarificationConditionOnly_NotSucceededOrFailed()
        {
            AiSessionManager.BeginSession("proc", "sess-clar");
            AiSessionManager.BeginRequest("sess-clar", "step1", "req-clar", new XrContextSnapshot());
            var clarResp = new AiQueryResponse
            {
                RequestId = "req-clar",
                Status = AiRequestStatus.ClarificationRequired,
                ClarificationQuestion = "Which button are you referring to?",
                InterpretedIntent = "missing_context_question"
            };
            AiSessionManager.TryCommitResponse("sess-clar", "req-clar", clarResp,
                AiResponseValidator.Validate(new AiQueryRequest { RequestId = "req-clar" }, clarResp));

            var clarCond = new AiClarificationRequiredCondition("sess-clar");
            var succCond = new AiResponseSucceededCondition("sess-clar");
            var failCond = new AiResponseFailedCondition("sess-clar");

            IStageProcess cP = clarCond.GetActiveProcess(); cP.Start(); Assert.IsFalse(cP.Update().MoveNext()); cP.End();
            IStageProcess sP = succCond.GetActiveProcess(); sP.Start(); Assert.IsTrue(sP.Update().MoveNext()); sP.End();
            IStageProcess fP = failCond.GetActiveProcess(); fP.Start(); Assert.IsTrue(fP.Update().MoveNext()); fP.End();

            Assert.IsTrue(clarCond.Data.IsCompleted);
            Assert.IsFalse(succCond.Data.IsCompleted);
            Assert.IsFalse(failCond.Data.IsCompleted);
        }
    }
}
