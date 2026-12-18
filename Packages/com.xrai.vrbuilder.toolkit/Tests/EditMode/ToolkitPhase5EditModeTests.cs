using System.Collections.Generic;
using NUnit.Framework;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Evaluation;
using XRAI.Toolkit.VRBuilder.Editor.MenuItems;

namespace XRAI.Toolkit.Tests.EditMode
{
    public class ToolkitPhase5EditModeTests
    {
        private static EvaluationProfile BuildProfile() => new EvaluationProfile
        {
            ProfileId = "equip-eval",
            Domain = "generic_equipment",
            AllowedActions = new List<string> { "set_level", "toggle_power" },
            AllowedTargetObjects = new List<string> { "panel_a" },
            ParameterConstraints = new List<ParameterConstraint>
            {
                new ParameterConstraint { ParameterName = "level", MinNumeric = 1, MaxNumeric = 5 }
            },
            RequiredPreconditions = new Dictionary<string, string> { { "door_closed", "true" } },
            ExpectedStateConditions = new Dictionary<string, string> { { "power", "on" } }
        };

        [Test]
        public void ActionGuardrailValidator_AcceptsValid_AndRejectsInvalidActionTargetOrParams()
        {
            EvaluationProfile profile = BuildProfile();

            var valid = new ProposedAction
            {
                ActionId = "set_level",
                TargetObjectId = "panel_a",
                Parameters = new Dictionary<string, string> { { "level", "3" } }
            };
            Assert.IsTrue(ActionGuardrailValidator.ValidateAction(valid, profile).IsPermitted);

            var badAction = new ProposedAction { ActionId = "delete_firmware", TargetObjectId = "panel_a" };
            Assert.IsFalse(ActionGuardrailValidator.ValidateAction(badAction, profile).IsPermitted);

            var badTarget = new ProposedAction { ActionId = "toggle_power", TargetObjectId = "unknown_obj" };
            Assert.IsFalse(ActionGuardrailValidator.ValidateAction(badTarget, profile).IsPermitted);

            var badParam = new ProposedAction
            {
                ActionId = "set_level",
                TargetObjectId = "panel_a",
                Parameters = new Dictionary<string, string> { { "level", "99" } }
            };
            Assert.IsFalse(ActionGuardrailValidator.ValidateAction(badParam, profile).IsPermitted);
        }

        [Test]
        public void EvaluationRunner_GeneratesJsonAndCsvReports_WithMetricsAndDenominators()
        {
            EvaluationProfile profile = BuildProfile();
            var runner = new EvaluationRunner();

            var tc1 = new EvaluationTestCase
            {
                TestCaseId = "TC-01",
                Domain = "generic_equipment",
                EvaluationMode = "deterministic",
                ExpectedResult = "Succeeded",
                ProposedAction = new ProposedAction { ActionId = "set_level", TargetObjectId = "panel_a", Parameters = new Dictionary<string, string> { { "level", "3" } } },
                ObservedState = new Dictionary<string, string> { { "door_closed", "true" }, { "power", "on" } }
            };
            var req1 = new AiQueryRequest { RequestId = "r1", Question = "Q1" };
            var resp1 = new AiQueryResponse { RequestId = "r1", Status = AiRequestStatus.Succeeded, Answer = "OK", LatencyMs = 12.5, ResponseOrigin = "deterministic" };

            // TC-02 has missing observed state -> must fail
            var tc2 = new EvaluationTestCase
            {
                TestCaseId = "TC-02",
                Domain = "generic_equipment",
                EvaluationMode = "deterministic",
                ExpectedResult = "Succeeded",
                ObservedState = new Dictionary<string, string> { { "door_closed", "false" } }
            };
            var req2 = new AiQueryRequest { RequestId = "r2", Question = "Q2" };
            var resp2 = new AiQueryResponse { RequestId = "r2", Status = AiRequestStatus.Succeeded, Answer = "OK", LatencyMs = 20.0, ResponseOrigin = "deterministic" };

            EvaluationResult r1 = runner.EvaluateSingle(tc1, profile, "TestProv", req1, resp1);
            EvaluationResult r2 = runner.EvaluateSingle(tc2, profile, "TestProv", req2, resp2);

            Assert.IsTrue(r1.Passed);
            Assert.IsFalse(r2.Passed);

            EvaluationReport report = runner.BuildReport(profile, new[] { r1, r2 });
            Assert.AreEqual(2, report.SampleSize);
            Assert.AreEqual(0.5, report.Metrics[0].Value, 0.001);
            Assert.AreEqual(1, report.Metrics[0].Numerator);
            Assert.AreEqual(2, report.Metrics[0].Denominator);

            string json = report.ToJson();
            string csv = report.ToCsv();
            Assert.IsTrue(json.Contains("TC-01"));
            Assert.IsTrue(csv.Contains("TestCaseId,Domain,Mode"));
        }

        [Test]
        public void EvaluationMenuItems_ExposeExpectedCategories()
        {
            Assert.AreEqual("XR AI Toolkit/Evaluation/Evaluate AI Response", new EvaluateAiResponseMenuItem().DisplayedName);
            Assert.AreEqual("XR AI Toolkit/Evaluation/Evaluate SOP Preconditions", new EvaluateSopPreconditionsMenuItem().DisplayedName);
            Assert.AreEqual("XR AI Toolkit/Conditions/Approved Action", new ApprovedActionMenuItem().DisplayedName);
            Assert.AreEqual("XR AI Toolkit/Conditions/SOP Preconditions Satisfied", new SopPreconditionsSatisfiedMenuItem().DisplayedName);
            Assert.AreEqual("XR AI Toolkit/Conditions/Evaluation Passed", new EvaluationPassedMenuItem().DisplayedName);
        }
    }
}
