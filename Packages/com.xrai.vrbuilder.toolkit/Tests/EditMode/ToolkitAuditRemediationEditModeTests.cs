using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using XRAI.Toolkit.Runtime.Context;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Evaluation;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Session;
using XRAI.Toolkit.Runtime.Validation;

namespace XRAI.Toolkit.Tests.EditMode
{
    public class ToolkitAuditRemediationEditModeTests
    {
        private static EvaluationProfile CreateProfile() => new EvaluationProfile
        {
            ProfileId = "audit-profile",
            Domain = "generic",
            AllowedActions = new List<string> { "press_btn" },
            AllowedTargetObjects = new List<string> { "obj_a" },
            RequiredPreconditions = new Dictionary<string, string> { { "ready", "true" } },
            ExpectedStateConditions = new Dictionary<string, string> { { "power", "on" } }
        };

        [SetUp]
        public void SetUp()
        {
            ContextManager.ResetAll();
            AiSessionManager.ResetAll();
        }

        // --- DEF-005 ---
        [TestCase("Succeeded")]
        [TestCase("succeeded")]
        [TestCase("SUCCEEDED")]
        public void DEF005_ExpectedSuccessCasing_StillEnforcesAllValidations(string expectedStatus)
        {
            var runner = new EvaluationRunner();
            EvaluationProfile profile = CreateProfile();
            var req = new AiQueryRequest { RequestId = "req-1", Question = "Power on?" };

            var invalidSchema = new AiQueryResponse { RequestId = "req-1", Status = AiRequestStatus.Succeeded, Answer = "" };
            Assert.IsFalse(runner.EvaluateSingle(new EvaluationTestCase
            {
                TestCaseId = "bad-schema",
                ExpectedResult = expectedStatus,
                ObservedState = new Dictionary<string, string> { { "ready", "true" }, { "power", "on" } }
            }, profile, "Mock", req, invalidSchema).Passed);

            var validResp = new AiQueryResponse { RequestId = "req-1", Status = AiRequestStatus.Succeeded, Answer = "Press button." };
            Assert.IsFalse(runner.EvaluateSingle(new EvaluationTestCase
            {
                TestCaseId = "bad-action",
                ExpectedResult = expectedStatus,
                ProposedAction = new ProposedAction { ActionId = "disallowed", TargetObjectId = "obj_a" },
                ObservedState = new Dictionary<string, string> { { "ready", "true" }, { "power", "on" } }
            }, profile, "Mock", req, validResp).Passed);

            Assert.IsFalse(runner.EvaluateSingle(new EvaluationTestCase
            {
                TestCaseId = "bad-precond",
                ExpectedResult = expectedStatus,
                ObservedState = new Dictionary<string, string> { { "ready", "false" }, { "power", "on" } }
            }, profile, "Mock", req, validResp).Passed);

            Assert.IsFalse(runner.EvaluateSingle(new EvaluationTestCase
            {
                TestCaseId = "bad-state",
                ExpectedResult = expectedStatus,
                ObservedState = new Dictionary<string, string> { { "ready", "true" }, { "power", "off" } }
            }, profile, "Mock", req, validResp).Passed);

            Assert.IsTrue(runner.EvaluateSingle(new EvaluationTestCase
            {
                TestCaseId = "all-valid",
                ExpectedResult = expectedStatus,
                ProposedAction = new ProposedAction { ActionId = "press_btn", TargetObjectId = "obj_a" },
                ObservedState = new Dictionary<string, string> { { "ready", "true" }, { "power", "on" } }
            }, profile, "Mock", req, validResp).Passed);
        }

        [Test]
        public void DEF005_MalformedClarification_ExpectedRejection_AndInvalidExpectedStatus()
        {
            var runner = new EvaluationRunner();
            EvaluationProfile profile = CreateProfile();
            var req = new AiQueryRequest { RequestId = "req-2", Question = "Which?" };

            var malformedClar = new AiQueryResponse
            {
                RequestId = "req-2",
                Status = AiRequestStatus.ClarificationRequired,
                ClarificationQuestion = "",
                Answer = "Ambiguous"
            };
            Assert.IsFalse(runner.EvaluateSingle(new EvaluationTestCase
            {
                TestCaseId = "malformed-clar",
                ExpectedResult = "ClarificationRequired"
            }, profile, "Mock", req, malformedClar).Passed);

            var rejectedResp = new AiQueryResponse
            {
                RequestId = "req-2",
                Status = AiRequestStatus.ValidationFailed,
                Error = new AiError { Code = "ACTION_REJECTED", Message = "Disallowed action" }
            };
            EvaluationResult rejectRes = runner.EvaluateSingle(new EvaluationTestCase
            {
                TestCaseId = "expected-rejection",
                ExpectedResult = "ValidationFailed",
                ProposedAction = new ProposedAction { ActionId = "hack", TargetObjectId = "obj_a" }
            }, profile, "Mock", req, rejectedResp);
            Assert.IsTrue(rejectRes.Passed);
            Assert.AreEqual(true, rejectRes.ActionRejectedAsExpected);

            var okResp = new AiQueryResponse { RequestId = "req-2", Status = AiRequestStatus.Succeeded, Answer = "OK" };
            Assert.IsFalse(runner.EvaluateSingle(new EvaluationTestCase { TestCaseId = "bogus", ExpectedResult = "NotAStatus" }, profile, "Mock", req, okResp).Passed);
            Assert.IsFalse(runner.EvaluateSingle(new EvaluationTestCase { TestCaseId = "numeric", ExpectedResult = "1" }, profile, "Mock", req, okResp).Passed);
            Assert.IsFalse(runner.EvaluateSingle(new EvaluationTestCase { TestCaseId = "pending", ExpectedResult = "Pending" }, profile, "Mock", req, new AiQueryResponse { RequestId = "req-2", Status = AiRequestStatus.Pending }).Passed);
        }

        // --- DEF-006 ---
        [Test]
        public void DEF006_Correlation_ValidatorAndSessionManager_EnforceRequestSessionAndContext()
        {
            var req = new AiQueryRequest
            {
                RequestId = "r-10",
                SessionId = "s-A",
                Context = new XrContextSnapshot { ContextId = "ctx-10" }
            };

            // Correct
            Assert.IsTrue(AiResponseValidator.Validate(req, new AiQueryResponse
            {
                RequestId = "r-10", SessionId = "s-A", ContextId = "ctx-10", Status = AiRequestStatus.Succeeded, Answer = "OK"
            }).IsValid);

            // Incorrect session
            Assert.IsFalse(AiResponseValidator.Validate(req, new AiQueryResponse
            {
                RequestId = "r-10", SessionId = "s-B", ContextId = "ctx-10", Status = AiRequestStatus.Succeeded, Answer = "OK"
            }).IsValid);

            // Missing session (allowed when optional, rejected when requireSessionCorrelation: true)
            var missingSessionResp = new AiQueryResponse
            {
                RequestId = "r-10", SessionId = null, ContextId = "ctx-10", Status = AiRequestStatus.Succeeded, Answer = "OK"
            };
            Assert.IsTrue(AiResponseValidator.Validate(req, missingSessionResp).IsValid);
            Assert.IsFalse(AiResponseValidator.Validate(req, missingSessionResp, requireSessionCorrelation: true).IsValid);

            // Incorrect request ID
            Assert.IsFalse(AiResponseValidator.Validate(req, new AiQueryResponse
            {
                RequestId = "r-wrong", SessionId = "s-A", ContextId = "ctx-10", Status = AiRequestStatus.Succeeded, Answer = "OK"
            }).IsValid);

            // Incorrect context ID
            Assert.IsFalse(AiResponseValidator.Validate(req, new AiQueryResponse
            {
                RequestId = "r-10", SessionId = "s-A", ContextId = "ctx-wrong", Status = AiRequestStatus.Succeeded, Answer = "OK"
            }).IsValid);

            // Stale / concurrent / cross-session injection in AiSessionManager
            AiSessionManager.BeginSession("proc-1", "s-A", "SceneA");
            AiSessionManager.BeginSession("proc-2", "s-B", "SceneB");
            AiSessionManager.BeginRequest("s-A", "step-1", "r-1", new XrContextSnapshot { ContextId = "c-1" });
            AiSessionManager.BeginRequest("s-A", "step-1", "r-2", new XrContextSnapshot { ContextId = "c-2" }); // concurrent supersedes r-1

            var staleResp = new AiQueryResponse { RequestId = "r-1", SessionId = "s-A", ContextId = "c-1", Status = AiRequestStatus.Succeeded, Answer = "Stale" };
            Assert.IsFalse(AiSessionManager.TryCommitResponse("s-A", "r-1", staleResp, AiResponseValidator.Validate(req, staleResp)));

            var crossSessionResp = new AiQueryResponse { RequestId = "r-2", SessionId = "s-B", ContextId = "c-2", Status = AiRequestStatus.Succeeded, Answer = "Injected" };
            Assert.IsFalse(AiSessionManager.TryCommitResponse("s-A", "r-2", crossSessionResp, AiResponseValidator.Validate(req, crossSessionResp)));

            var validR2 = new AiQueryResponse { RequestId = "r-2", SessionId = "s-A", ContextId = "c-2", Status = AiRequestStatus.Succeeded, Answer = "Fresh" };
            Assert.IsTrue(AiSessionManager.TryCommitResponse("s-A", "r-2", validR2, new ValidationOutcome(true, true, false, Array.Empty<string>())));
        }

        // --- DEF-007 & DEF-008 ---
        [Test]
        public void DEF007_DEF008_ScopeIsolation_SharedObjects_AndBoundedRetention()
        {
            Assert.IsTrue(ContextManager.RegisterObject(new SemanticObjectDescriptor
            {
                ObjectId = "shared_hud", ScopeKey = "global", AllowShared = true,
                ObservedState = new Dictionary<string, string> { { "visible", "true" } }
            }));
            Assert.IsFalse(ContextManager.RegisterObject(new SemanticObjectDescriptor
            {
                ObjectId = "shared_hud", ScopeKey = "global", AllowShared = true,
                ObservedState = new Dictionary<string, string> { { "visible", "false" } }
            }));

            Assert.IsTrue(ContextManager.RegisterObject(new SemanticObjectDescriptor
            {
                ObjectId = "valve", ScopeKey = "SceneA",
                ObservedState = new Dictionary<string, string> { { "state", "open" } }
            }));
            Assert.IsTrue(ContextManager.RegisterObject(new SemanticObjectDescriptor
            {
                ObjectId = "valve", ScopeKey = "SceneB",
                ObservedState = new Dictionary<string, string> { { "state", "closed" } }
            }));

            var cmA = new ContextManager(new ContextEngineeringOptions { MaxRecentEvents = 3, MaxRetainedEventsPerSession = 20 })
            {
                ScopeKey = "SceneA"
            };
            for (int i = 0; i < 2000; i++)
            {
                cmA.RecordSessionInteraction("sess-A", "valve", $"act_{i}");
            }
            ContextManager.RecordInteraction("sess-B", "valve", "b_act", maxRetainedEvents: 20);

            Assert.AreEqual(20, ContextManager.GetSessionInteractions("sess-A").Count);
            Assert.AreEqual("act_1980", ContextManager.GetSessionInteractions("sess-A")[0].ActionName);

            XrContextSnapshot snapA = cmA.CaptureContext("sess-A", "proc-A", "step-1");
            Assert.AreEqual("open", snapA.Properties["observed:valve.state"]);
            Assert.AreEqual("true", snapA.Properties["observed:shared_hud.visible"]);
            // Truncated to MaxRecentEvents=3 in snapshot, while memory retains 20
            Assert.IsTrue(snapA.Properties.ContainsKey("recent_interactions"));
            Assert.AreEqual("valve:act_1997;valve:act_1998;valve:act_1999", snapA.Properties["recent_interactions"]);

            // Unload SceneA: SceneB and shared_hud remain intact; sess-A history cleaned on ResetScope
            AiSessionManager.BeginSession("proc-A", "sess-A", "SceneA");
            AiSessionManager.BeginSession("proc-B", "sess-B", "SceneB");
            ContextManager.UnregisterScope("SceneA");
            AiSessionManager.ResetScope("SceneA");

            Assert.IsFalse(ContextManager.TryGetObservedValue("valve", "state", out _, "SceneA"));
            Assert.IsTrue(ContextManager.TryGetObservedValue("valve", "state", out string bVal, "SceneB"));
            Assert.AreEqual("closed", bVal);
            Assert.IsTrue(ContextManager.TryGetObservedValue("shared_hud", "visible", out _, "SceneB"));
            Assert.AreEqual(0, ContextManager.GetSessionInteractions("sess-A").Count);
            Assert.AreEqual(1, ContextManager.GetSessionInteractions("sess-B").Count);
            Assert.IsTrue(AiSessionManager.TryGetSession("sess-B", out _));
        }

        // --- DEF-009 & DEF-010 ---
        [Test]
        public void DEF009_DEF010_VerificationSemantics_AndManualMetricDataset()
        {
            var req = new AiQueryRequest { RequestId = "r-v" };
            var resp = new AiQueryResponse { RequestId = "r-v", Status = AiRequestStatus.Succeeded, Answer = "OK", BackendVerified = true, VerificationStatus = "verified" };
            ValidationOutcome outcome = AiResponseValidator.Validate(req, resp, isTransportSuccess: true);
            Assert.IsTrue(outcome.IsTransportSuccess);
            Assert.IsTrue(outcome.IsValid);
            Assert.IsTrue(outcome.BackendReportedVerified);
            Assert.IsFalse(outcome.IndependentlyVerified);

            var runner = new EvaluationRunner();
            var profile = CreateProfile();
            var results = new[]
            {
                new EvaluationResult { TestCaseId = "1", EvaluationMode = "mock", Passed = true, SchemaValid = true, LatencyMs = 10, HasLatency = true, IntentMatched = true, CitationsResolved = true, ProcedureCompleted = true },
                new EvaluationResult { TestCaseId = "2", EvaluationMode = "mock", Passed = true, SchemaValid = true, LatencyMs = 20, HasLatency = true, IntentMatched = true, CitationsResolved = false, ActionRejectedAsExpected = true },
                new EvaluationResult { TestCaseId = "3", EvaluationMode = "controlled_rest", Passed = false, SchemaValid = false, LatencyMs = 30, HasLatency = true, IntentMatched = false, FalseCompletion = true, ProcedureCompleted = false },
                new EvaluationResult { TestCaseId = "4", EvaluationMode = "live", Passed = true, SchemaValid = true, LatencyMs = 40, HasLatency = true, ActionRejectedAsExpected = false, ProcedureCompleted = true },
                new EvaluationResult { TestCaseId = "5", EvaluationMode = "live", Passed = true, SchemaValid = true, LatencyMs = 0, HasLatency = false }, // missing latency
                new EvaluationResult { TestCaseId = "6", EvaluationMode = "mock", Skipped = true, Passed = true, LatencyMs = 999, HasLatency = true },
                new EvaluationResult { TestCaseId = "7", EvaluationMode = "live", Blocked = true, Passed = true, LatencyMs = 999, HasLatency = true }
            };

            EvaluationReport report = runner.BuildReport(profile, results);
            Assert.AreEqual(5, report.SampleSize); // Skipped & Blocked excluded
            Assert.AreEqual(0.8, report.Metrics.First(m => m.Name == "test_pass_rate").Value, 1e-6); // 4/5
            Assert.AreEqual(0.8, report.Metrics.First(m => m.Name == "schema_validity_rate").Value, 1e-6); // 4/5
            Assert.AreEqual(2.0 / 3.0, report.Metrics.First(m => m.Name == "intent_accuracy").Value, 1e-6); // 2/3
            Assert.AreEqual(0.5, report.Metrics.First(m => m.Name == "citation_resolution_rate").Value, 1e-6); // 1/2
            Assert.AreEqual(0.5, report.Metrics.First(m => m.Name == "invalid_action_rejection_rate").Value, 1e-6); // 1/2
            Assert.AreEqual(0.2, report.Metrics.First(m => m.Name == "false_completion_rate").Value, 1e-6); // 1/5
            Assert.AreEqual(2.0 / 3.0, report.Metrics.First(m => m.Name == "procedure_completion_rate").Value, 1e-6); // 2/3

            // Latencies present: [10, 20, 30, 40] -> mean=25, p50=lat[floor(0.5*3)]=lat[1]=20, p95=lat[floor(0.95*3)]=lat[2]=30, max=40
            var meanM = report.Metrics.First(m => m.Name == "mean_latency_ms");
            Assert.AreEqual(4, meanM.Denominator);
            Assert.AreEqual(25.0, meanM.Value, 1e-6);
            Assert.AreEqual(20.0, report.Metrics.First(m => m.Name == "p50_latency_ms").Value, 1e-6);
            Assert.AreEqual(30.0, report.Metrics.First(m => m.Name == "p95_latency_ms").Value, 1e-6);
            Assert.AreEqual(40.0, report.Metrics.First(m => m.Name == "max_latency_ms").Value, 1e-6);

            Assert.IsTrue(report.MetricsByMode.ContainsKey("mock"));
            Assert.IsTrue(report.MetricsByMode.ContainsKey("controlled_rest"));
            Assert.IsTrue(report.MetricsByMode.ContainsKey("live"));
        }
    }
}
