using NUnit.Framework;
using XRAI.Toolkit.Runtime.Context;
using XRAI.Toolkit.Runtime.Evaluation;
using XRAI.Toolkit.Runtime.Safety;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiBatchF09I09J03Tests
    {
        [Test]
        public void AnimatorActionAdapter_RejectsUnallowlistedTriggerOrNullAnimator()
        {
            var adapter = new AnimatorActionAdapter();
            adapter.AllowTrigger("Wave");
            Assert.IsFalse(adapter.TrySetTrigger(null, "Wave"));
            Assert.IsFalse(adapter.TrySetTrigger(null, "DeleteAll"));
        }

        [Test]
        public void EvidenceGroundingChecker_ValidatesCitationPresence()
        {
            var ok = EvidenceGroundingChecker.Verify("Per [doc-1], keep valve closed.", new[] { "doc-1" });
            Assert.IsTrue(ok.IsGrounded);

            var bad = EvidenceGroundingChecker.Verify("Just guess.", new[] { "doc-1" });
            Assert.IsFalse(bad.IsGrounded);
        }

        [Test]
        public void ModelComparisonRanker_PrefersHigherPassRateThenLowerLatency()
        {
            var ranked = ModelComparisonRanker.Rank(new[]
            {
                new ModelComparisonEntry { ModelName = "slow_good", PassRate = 1.0, MeanLatencyMs = 800 },
                new ModelComparisonEntry { ModelName = "fast_good", PassRate = 1.0, MeanLatencyMs = 160 },
                new ModelComparisonEntry { ModelName = "bad", PassRate = 0.2, MeanLatencyMs = 50 }
            });
            Assert.AreEqual("fast_good", ranked[0].ModelName);
            Assert.AreEqual("slow_good", ranked[1].ModelName);
            Assert.AreEqual("bad", ranked[2].ModelName);
        }
    }
}
