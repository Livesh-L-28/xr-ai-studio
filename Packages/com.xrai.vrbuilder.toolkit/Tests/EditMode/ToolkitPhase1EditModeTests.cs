using System.Linq;
using NUnit.Framework;
using VRBuilder.Core;
using VRBuilder.Core.Editor.Configuration;
using VRBuilder.Core.Entities.Factories;
using XRAI.Toolkit.Runtime;
using XRAI.Toolkit.VRBuilder.Behaviors;
using XRAI.Toolkit.VRBuilder.Conditions;
using XRAI.Toolkit.VRBuilder.Editor.MenuItems;

namespace XRAI.Toolkit.Tests.EditMode
{
    public class ToolkitPhase1EditModeTests
    {
        [SetUp]
        public void SetUp()
        {
            ToolkitDiagnosticRegistry.Reset();
        }

        [Test]
        public void MenuItems_ExposeExpectedCategoryAndCreateValidInstances()
        {
            var behaviorMenu = new ToolkitProbeBehaviorMenuItem();
            var conditionMenu = new ToolkitProbeConditionMenuItem();

            Assert.AreEqual("XR AI Toolkit/Diagnostic Probe", behaviorMenu.DisplayedName);
            Assert.AreEqual("XR AI Toolkit/Diagnostic Condition", conditionMenu.DisplayedName);

            Assert.IsInstanceOf<ToolkitProbeBehavior>(behaviorMenu.GetNewItem());
            Assert.IsInstanceOf<ToolkitProbeCondition>(conditionMenu.GetNewItem());
        }

        [Test]
        public void Process_WithProbeBehaviorAndCondition_RoundTripsThroughVRBuilderSerializer()
        {
            IProcess process = EntityFactory.CreateProcess("Diagnostic Demo Process");
            IStep executeStep = EntityFactory.CreateStep("Execute Diagnostic Behavior");
            IStep evaluateStep = EntityFactory.CreateStep("Evaluate Diagnostic Condition");

            var probeBehavior = new ToolkitProbeBehavior("Phase 1 diagnostic check", true, "phase1.signal", "ready");
            executeStep.Data.Behaviors.Data.Behaviors.Add(probeBehavior);

            var probeCondition = new ToolkitProbeCondition("phase1.signal", "ready");
            evaluateStep.Data.Transitions.Data.Transitions.Clear();
            ITransition toComplete = EntityFactory.CreateTransition();
            toComplete.Data.Conditions.Add(probeCondition);
            toComplete.Data.TargetStep = null;
            evaluateStep.Data.Transitions.Data.Transitions.Add(toComplete);

            executeStep.Data.Transitions.Data.Transitions.Clear();
            ITransition toEvaluate = EntityFactory.CreateTransition();
            toEvaluate.Data.TargetStep = evaluateStep;
            executeStep.Data.Transitions.Data.Transitions.Add(toEvaluate);

            process.Data.FirstChapter.Data.FirstStep = executeStep;
            process.Data.FirstChapter.Data.Steps.Add(executeStep);
            process.Data.FirstChapter.Data.Steps.Add(evaluateStep);

            byte[] serialized = EditorConfigurator.Instance.Serializer.ProcessToByteArray(process);
            Assert.IsNotNull(serialized);
            Assert.Greater(serialized.Length, 0);

            IProcess deserialized = EditorConfigurator.Instance.Serializer.ProcessFromByteArray(serialized);
            Assert.IsNotNull(deserialized);
            Assert.AreEqual("Diagnostic Demo Process", deserialized.Data.Name);

            IStep restoredExec = deserialized.Data.FirstChapter.Data.Steps.First(s => s.Data.Name == "Execute Diagnostic Behavior");
            var restoredBehavior = restoredExec.Data.Behaviors.Data.Behaviors.First() as ToolkitProbeBehavior;
            Assert.IsNotNull(restoredBehavior);
            Assert.AreEqual("Phase 1 diagnostic check", restoredBehavior.Data.Message);
            Assert.AreEqual("phase1.signal", restoredBehavior.Data.SignalKey);
            Assert.AreEqual("ready", restoredBehavior.Data.SignalValue);

            IStep restoredEval = deserialized.Data.FirstChapter.Data.Steps.First(s => s.Data.Name == "Evaluate Diagnostic Condition");
            var restoredCondition = restoredEval.Data.Transitions.Data.Transitions.First().Data.Conditions.First() as ToolkitProbeCondition;
            Assert.IsNotNull(restoredCondition);
            Assert.AreEqual("phase1.signal", restoredCondition.Data.SignalKey);
            Assert.AreEqual("ready", restoredCondition.Data.ExpectedValue);
        }

        [Test]
        public void Condition_DoesNotCompleteOnMissingSignalOrFastForward()
        {
            var condition = new ToolkitProbeCondition("phase1.signal", "ready");
            IStageProcess active = condition.GetActiveProcess();

            active.Start();
            var enumerator = active.Update();
            Assert.IsTrue(enumerator.MoveNext());
            Assert.IsFalse(condition.Data.IsCompleted);

            active.FastForward();
            active.End();
            Assert.IsFalse(condition.Data.IsCompleted);
        }
    }
}
