using System;
using System.Collections.Generic;
using NUnit.Framework;
using XRAI.Toolkit.Runtime.Agents;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Safety;
using XRAI.Toolkit.Runtime.Voice;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiBatch4ReqsTests
    {
        [Test]
        public void RateLimiter_EnforcesSlidingWindow()
        {
            var rl = new SlidingWindowRateLimiter { MaxRequests = 2, Window = TimeSpan.FromSeconds(10) };
            var t0 = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            Assert.IsTrue(rl.TryAcquire("u1", t0));
            Assert.IsTrue(rl.TryAcquire("u1", t0.AddSeconds(1)));
            Assert.IsFalse(rl.TryAcquire("u1", t0.AddSeconds(2)));
            Assert.IsTrue(rl.TryAcquire("u1", t0.AddSeconds(12)));
        }

        [Test]
        public void AudioNoiseAndNormalizer_GatesSilenceAndNormalizesPeak()
        {
            var gated = AudioNoiseAndNormalizer.ApplyNoiseGate(new[] { 0.005f, 0.2f, -0.004f }, 0.01f);
            Assert.AreEqual(0f, gated[0]);
            Assert.AreEqual(0.2f, gated[1]);
            Assert.AreEqual(0f, gated[2]);

            var norm = AudioNoiseAndNormalizer.PeakNormalize(new[] { 0.25f, -0.5f }, 0.9f);
            Assert.AreEqual(-0.9f, norm[1], 1e-4f);
        }

        [Test]
        public void MetadataPermissionFilter_AllowsOnlyAuthorizedDocuments()
        {
            var items = new[]
            {
                new RankedEvidenceItem { DocumentId = "pub", ChunkId = "c1" },
                new RankedEvidenceItem { DocumentId = "secret", ChunkId = "c2" }
            };
            var allowed = MetadataPermissionFilter.FilterByAllowedDocuments(items, new HashSet<string> { "pub" });
            Assert.AreEqual(1, allowed.Count);
            Assert.AreEqual("pub", allowed[0].DocumentId);
        }

        [Test]
        public void AgentTemplateRegistry_ProvidesReusableTemplates()
        {
            Assert.GreaterOrEqual(AgentTemplateRegistry.GetAll().Count, 3);
            Assert.IsTrue(AgentTemplateRegistry.TryGet("researcher", out var p));
            Assert.AreEqual("Researcher", p.Role);
        }
    }
}
