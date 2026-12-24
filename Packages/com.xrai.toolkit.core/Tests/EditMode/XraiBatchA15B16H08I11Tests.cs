using System;
using System.Collections.Generic;
using NUnit.Framework;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Providers;
using XRAI.Toolkit.Runtime.Safety;
using XRAI.Toolkit.Runtime.Workflow;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiBatchA15B16H08I11Tests
    {
        [Test]
        public void PromptPrefixCache_RespectsTtl()
        {
            var cache = new PromptPrefixCache();
            cache.Set("k1", "cached", TimeSpan.FromMinutes(1));
            Assert.IsTrue(cache.TryGet("k1", out var val));
            Assert.AreEqual("cached", val);
            Assert.IsFalse(cache.TryGet("k1", out _, DateTime.UtcNow.AddMinutes(5)));
        }

        [Test]
        public void RetrievalMetricsCalculator_ComputesRecallAndPrecision()
        {
            var m = RetrievalMetricsCalculator.Compute(
                new[] { "d1", "d2", "d3" },
                new HashSet<string> { "d2", "d4" },
                k: 2);
            Assert.AreEqual(0.5, m.RecallAtK, 1e-6);
            Assert.AreEqual(0.5, m.PrecisionAtK, 1e-6);
        }

        [Test]
        public void EventTriggerRouter_DispatchesToSubscribers()
        {
            var router = new EventTriggerRouter();
            string seen = null;
            router.Subscribe("object_selected", p => seen = p);
            Assert.AreEqual(1, router.Dispatch("object_selected", "valve_01"));
            Assert.AreEqual("valve_01", seen);
            Assert.AreEqual(0, router.Dispatch("unknown_event"));
        }

        [Test]
        public void EndpointAllowlistPolicy_BlocksDisallowedHostsAndSchemes()
        {
            var policy = new EndpointAllowlistPolicy();
            policy.AllowHost("127.0.0.1");
            Assert.IsTrue(policy.IsAllowed("http://127.0.0.1:11434/api/tags", out _));
            Assert.IsFalse(policy.IsAllowed("http://evil.example.com/hook", out _));
            Assert.IsFalse(policy.IsAllowed("file:///etc/passwd", out _));
        }
    }
}
