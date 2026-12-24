using NUnit.Framework;
using UnityEngine;
using XRAI.Toolkit.Runtime.Configuration;
using XRAI.Toolkit.Runtime.Context;
using XRAI.Toolkit.Runtime.Memory;
using XRAI.Toolkit.Runtime.Voice;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiDomainsGEFJTests
    {
        [Test]
        public void UserProfileStore_UpsertGetAndRemove_Work()
        {
            var store = new UserProfileStore();
            store.Upsert(new UserProfileRecord { UserId = "u1", DisplayName = "Alex", PreferredLanguage = "en" });
            Assert.IsTrue(store.TryGet("u1", out var p));
            Assert.AreEqual("Alex", p.DisplayName);
            Assert.IsTrue(store.Remove("u1"));
            Assert.IsFalse(store.TryGet("u1", out _));
        }

        [Test]
        public void SpeechInterruptionController_RaisesEventOnlyWhileSpeaking()
        {
            var ctrl = new SpeechInterruptionController();
            int fired = 0;
            ctrl.Interrupted += () => fired++;

            Assert.IsFalse(ctrl.NotifyUserSpeechDetected());
            ctrl.NotifyPlaybackStarted();
            Assert.IsTrue(ctrl.NotifyUserSpeechDetected());
            Assert.AreEqual(1, fired);
            Assert.AreEqual(1, ctrl.InterruptionCount);
            Assert.IsFalse(ctrl.IsSpeaking);
        }

        [Test]
        public void SpatialRelationshipCalculator_IdentifiesFrontAndBehind()
        {
            string front = SpatialRelationshipCalculator.DescribeRelationship(Vector3.zero, Vector3.forward, new Vector3(0, 0, 2f));
            Assert.IsTrue(front.Contains("in front"));
            string behind = SpatialRelationshipCalculator.DescribeRelationship(Vector3.zero, Vector3.forward, new Vector3(0, 0, -2f));
            Assert.IsTrue(behind.Contains("behind"));
        }

        [Test]
        public void DeploymentPolicyConfig_ProductionDisallowsMockProvider()
        {
            var prod = DeploymentPolicyConfig.CreateDefault(ReleaseStageKind.Production);
            Assert.IsFalse(prod.AllowMockProvider);
            Assert.IsTrue(prod.RequireHumanConfirmationForActions);
            Assert.IsTrue(prod.EnablePiiRedaction);
        }
    }
}
