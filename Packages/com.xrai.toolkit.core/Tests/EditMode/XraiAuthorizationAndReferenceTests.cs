using System;
using System.Collections.Generic;
using NUnit.Framework;
using XRAI.Toolkit.Runtime.Actions;
using XRAI.Toolkit.Runtime.Templates;
using XRAI.Toolkit.Runtime.Workflow;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiAuthorizationAndReferenceTests
    {
        [Test]
        public void ActionAuthorization_ValidToken_ConsumesOnceAndRejectsReplay()
        {
            var svc = new ActionAuthorizationService();
            var parms = new Dictionary<string, string> { { "state", "on" } };
            var token = svc.IssueApproval("req-1", "toggle_power", "obj-1", parms, TimeSpan.FromMinutes(1));

            var first = svc.ConsumeAndValidate(token.TokenId, "req-1", "toggle_power", "obj-1", parms);
            Assert.IsTrue(first.Authorized);
            Assert.AreEqual("AUTHORIZED", first.Code);

            var replay = svc.ConsumeAndValidate(token.TokenId, "req-1", "toggle_power", "obj-1", parms);
            Assert.IsFalse(replay.Authorized);
            Assert.AreEqual("REPLAYED_TOKEN", replay.Code);
        }

        [Test]
        public void ActionAuthorization_RejectsExpiredAndMismatchedTokens()
        {
            var svc = new ActionAuthorizationService();
            var parms = new Dictionary<string, string> { { "mode", "cool" } };
            var token = svc.IssueApproval("req-2", "set_mode", "ac-unit", parms, TimeSpan.FromSeconds(10));

            var expired = svc.ConsumeAndValidate(token.TokenId, "req-2", "set_mode", "ac-unit", parms, DateTime.UtcNow.AddMinutes(5));
            Assert.IsFalse(expired.Authorized);
            Assert.AreEqual("EXPIRED_TOKEN", expired.Code);

            var reqMismatch = svc.ConsumeAndValidate(token.TokenId, "req-other", "set_mode", "ac-unit", parms);
            Assert.IsFalse(reqMismatch.Authorized);
            Assert.AreEqual("REQUEST_MISMATCH", reqMismatch.Code);

            var actionMismatch = svc.ConsumeAndValidate(token.TokenId, "req-2", "other_action", "ac-unit", parms);
            Assert.IsFalse(actionMismatch.Authorized);
            Assert.AreEqual("ACTION_MISMATCH", actionMismatch.Code);

            var targetMismatch = svc.ConsumeAndValidate(token.TokenId, "req-2", "set_mode", "other-obj", parms);
            Assert.IsFalse(targetMismatch.Authorized);
            Assert.AreEqual("TARGET_MISMATCH", targetMismatch.Code);

            var paramMismatch = svc.ConsumeAndValidate(token.TokenId, "req-2", "set_mode", "ac-unit",
                new Dictionary<string, string> { { "mode", "heat" } });
            Assert.IsFalse(paramMismatch.Authorized);
            Assert.AreEqual("PARAMETER_MISMATCH", paramMismatch.Code);

            var missing = svc.ConsumeAndValidate("", "req-2", "set_mode", "ac-unit", parms);
            Assert.IsFalse(missing.Authorized);
            Assert.AreEqual("MISSING_TOKEN", missing.Code);
        }

        [Test]
        public void ReferenceTemplate_SceneVoiceKnowledgeAssistant_IsValid()
        {
            Assert.IsTrue(ApplicationTemplateRegistry.TryGet("scene_voice_knowledge_assistant", out var def));
            Assert.IsTrue(def.IsAvailable);

            var graph = ApplicationTemplateRegistry.Build("scene_voice_knowledge_assistant");
            var report = WorkflowNodeSchemaRegistry.ValidateGraph(graph, requireHumanConfirmationForActions: true);
            Assert.IsTrue(report.IsValid, $"Reference template failed validation with {report.ErrorCount} errors.");
            Assert.AreEqual(12, graph.Nodes.Count);
        }
    }
}
