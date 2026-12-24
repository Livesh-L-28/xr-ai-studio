using System.Threading.Tasks;
using NUnit.Framework;
using XRAI.Toolkit.Runtime.Evaluation;
using XRAI.Toolkit.Runtime.Voice;
using XRAI.Toolkit.Runtime.Workflow;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiBatchE11H11J08Tests
    {
        private sealed class FakeSink : IAvatarLipSyncSink
        {
            public float LastWeight;
            public void SetMouthOpenWeight(float normalizedWeight01) => LastWeight = normalizedWeight01;
        }

        [Test]
        public void AmplitudeLipSyncDriver_MapsRmsToClampedWeight()
        {
            var sink = new FakeSink();
            var driver = new AmplitudeLipSyncDriver { Gain = 4.0f };
            float w = driver.UpdateFromSamples(new[] { 0.1f, -0.1f, 0.1f, -0.1f }, sink);
            Assert.AreEqual(0.4f, w, 1e-4f);
            Assert.AreEqual(w, sink.LastWeight, 1e-4f);
        }

        [Test]
        public async Task ParallelBranchExecutor_PreservesOrderAndConcurrency()
        {
            var results = await ParallelBranchExecutor.ExecuteAllAsync(new System.Func<System.Threading.CancellationToken, Task<int>>[]
            {
                ct => Task.FromResult(10),
                ct => Task.FromResult(20),
                ct => Task.FromResult(30)
            }, maxConcurrency: 2);

            Assert.AreEqual(3, results.Count);
            Assert.AreEqual(10, results[0]);
            Assert.AreEqual(20, results[1]);
            Assert.AreEqual(30, results[2]);
        }

        [Test]
        public void LatencyStatsCalculator_ComputesMinMaxMeanP95()
        {
            var stats = LatencyStatsCalculator.Compute(new[] { 100.0, 200.0, 300.0, 400.0, 500.0 });
            Assert.AreEqual(5, stats.Count);
            Assert.AreEqual(100.0, stats.MinMs);
            Assert.AreEqual(500.0, stats.MaxMs);
            Assert.AreEqual(300.0, stats.MeanMs);
            Assert.AreEqual(500.0, stats.P95Ms);
        }
    }
}
