using System.Collections;
using NUnit.Framework;
using UnityEngine.TestTools;
using VRBuilder.Core;
using XRAI.Toolkit.Runtime;
using XRAI.Toolkit.VRBuilder.Behaviors;
using XRAI.Toolkit.VRBuilder.Conditions;

namespace XRAI.Toolkit.Tests.PlayMode
{
    public class ToolkitPhase1PlayModeTests
    {
        [SetUp]
        public void SetUp()
        {
            ToolkitDiagnosticRegistry.Reset();
        }

        [UnityTest]
        public IEnumerator BehaviorAndCondition_ExecuteFullLifecycleAndResetOnRestart()
        {
            var behavior = new ToolkitProbeBehavior("PlayMode probe", true, "playmode.sig", "go");
            var condition = new ToolkitProbeCondition("playmode.sig", "go");

            IStageProcess condProcess = condition.GetActiveProcess();
            condProcess.Start();
            IEnumerator condLoop = condProcess.Update();

            // Condition must remain incomplete before signal is emitted.
            Assert.IsTrue(condLoop.MoveNext());
            Assert.IsFalse(condition.Data.IsCompleted);
            yield return null;

            // Execute behavior activating process (non-blocking).
            IStageProcess behProcess = behavior.GetActivatingProcess();
            behProcess.Start();
            IEnumerator behLoop = behProcess.Update();
            while (behLoop.MoveNext())
            {
                yield return behLoop.Current;
            }
            behProcess.End();

            // Diagnostic event was recorded.
            var events = ToolkitDiagnosticRegistry.GetEventsSnapshot();
            Assert.AreEqual(1, events.Count);
            Assert.AreEqual("PlayMode probe", events[0].Message);

            // Condition should now complete on next update iteration.
            Assert.IsFalse(condLoop.MoveNext());
            condProcess.End();
            Assert.IsTrue(condition.Data.IsCompleted);

            // Simulate process restart: clear signals and restart condition.
            ToolkitDiagnosticRegistry.Reset();
            condProcess.Start();
            Assert.IsFalse(condition.Data.IsCompleted);

            IEnumerator restartedLoop = condProcess.Update();
            Assert.IsTrue(restartedLoop.MoveNext());
            Assert.IsFalse(condition.Data.IsCompleted);
            condProcess.FastForward();
            condProcess.End();
            Assert.IsFalse(condition.Data.IsCompleted);
        }
    }
}
