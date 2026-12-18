using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine.TestTools;
using VRBuilder.Core;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Evaluation;
using XRAI.Toolkit.Runtime.Providers;
using XRAI.Toolkit.Runtime.Session;
using XRAI.Toolkit.VRBuilder;
using XRAI.Toolkit.VRBuilder.Behaviors;
using XRAI.Toolkit.VRBuilder.Conditions;

namespace XRAI.Toolkit.Tests.PlayMode
{
    public class ToolkitPhase5PlayModeTests
    {
        [SetUp]
        public void SetUp()
        {
            AiSessionManager.ResetAll();
            AiToolkitRuntimeRegistry.Provider = null;
            AiToolkitRuntimeRegistry.ActiveEvaluationProfile = null;
            AiToolkitRuntimeRegistry.SopEvaluator = null;
        }

        [UnityTest]
        public IEnumerator EvaluationBehaviorsAndConditions_GatePermittedAndRejectedActions()
        {
            AiToolkitRuntimeRegistry.Provider = new MockAiAssistantProvider();
            AiToolkitRuntimeRegistry.ActiveEvaluationProfile = new EvaluationProfile
            {
                ProfileId = "sop-1",
                Domain = "generic",
                AllowedActions = new List<string> { "press_start" },
                AllowedTargetObjects = new List<string> { "btn_start" }
            };

            var ask = new AskAiAssistantBehavior("How to start?", "sess-eval-1");
            IStageProcess pAsk = ask.GetActivatingProcess();
            pAsk.Start();
            while (pAsk.Update().MoveNext()) yield return null;
            pAsk.End();

            // Permitted action
            var evalGood = new EvaluateAiResponseBehavior("sess-eval-1", "press_start", "btn_start");
            IStageProcess pGood = evalGood.GetActivatingProcess();
            pGood.Start();
            while (pGood.Update().MoveNext()) yield return null;
            pGood.End();

            var approvedCond = new ApprovedActionCondition("sess-eval-1");
            IStageProcess cApp = approvedCond.GetActiveProcess();
            cApp.Start();
            Assert.IsFalse(cApp.Update().MoveNext());
            cApp.End();
            Assert.IsTrue(approvedCond.Data.IsCompleted);

            // Disallowed action must NOT satisfy ApprovedActionCondition
            var evalBad = new EvaluateAiResponseBehavior("sess-eval-1", "unsafe_override", "btn_start");
            IStageProcess pBad = evalBad.GetActivatingProcess();
            pBad.Start();
            while (pBad.Update().MoveNext()) yield return null;
            pBad.End();

            var approvedCond2 = new ApprovedActionCondition("sess-eval-1");
            IStageProcess cApp2 = approvedCond2.GetActiveProcess();
            cApp2.Start();
            Assert.IsTrue(cApp2.Update().MoveNext());
            cApp2.End();
            Assert.IsFalse(approvedCond2.Data.IsCompleted);

            // SOP preconditions evaluation
            var sopBeh = new EvaluateSopPreconditionsBehavior("sess-eval-1", "sop-1");
            IStageProcess pSop = sopBeh.GetActivatingProcess();
            pSop.Start();
            while (pSop.Update().MoveNext()) yield return null;
            pSop.End();

            var sopCond = new SopPreconditionsSatisfiedCondition("sess-eval-1");
            IStageProcess cSop = sopCond.GetActiveProcess();
            cSop.Start();
            Assert.IsFalse(cSop.Update().MoveNext());
            cSop.End();
            Assert.IsTrue(sopCond.Data.IsCompleted);
        }
    }
}
