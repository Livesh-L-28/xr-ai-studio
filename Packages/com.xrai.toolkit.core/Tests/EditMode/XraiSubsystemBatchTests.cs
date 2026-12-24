using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using NUnit.Framework;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Providers;
using XRAI.Toolkit.Runtime.Safety;
using XRAI.Toolkit.Runtime.Workflow;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiSubsystemBatchTests
    {
        [Test]
        public void FunctionCallingContracts_BuildsAndParsesToolCalls()
        {
            string tools = FunctionCallingContracts.BuildOpenAiToolsJson(new[]
            {
                new FunctionCallDefinition { Name = "get_temp", Description = "Reads temperature" }
            });
            Assert.IsTrue(tools.Contains("get_temp"));

            string resp = "{\"choices\":[{\"message\":{\"tool_calls\":[{\"id\":\"call_1\",\"function\":{\"name\":\"get_temp\",\"arguments\":\"{\\\"zone\\\":\\\"A\\\"}\"}}]}}]}";
            var calls = FunctionCallingContracts.ParseOpenAiToolCalls(resp);
            Assert.AreEqual(1, calls.Count);
            Assert.AreEqual("get_temp", calls[0].Name);
            Assert.AreEqual("A", calls[0].Arguments["zone"]);
        }

        [Test]
        public void EntityGraphRagIndex_RetrievesMultiHopNeighborhood()
        {
            var g = new EntityGraphRagIndex();
            g.AddTriple("Pump-1", "feeds", "Valve-102");
            g.AddTriple("Valve-102", "located_in", "Bay-3");

            Assert.AreEqual(1, g.QueryNeighborhood("Pump-1", maxHops: 1).Count);
            Assert.AreEqual(2, g.QueryNeighborhood("Pump-1", maxHops: 2).Count);
        }

        [Test]
        public async Task BoundedLoopExecutor_EnforcesMaxIterationsAndEarlyStop()
        {
            var capped = await BoundedLoopExecutor.RunAsync(3, (i, ct) => Task.FromResult(true));
            Assert.AreEqual(3, capped.IterationsExecuted);
            Assert.IsTrue(capped.HitIterationLimit);

            var early = await BoundedLoopExecutor.RunAsync(10, (i, ct) => Task.FromResult(i < 1));
            Assert.AreEqual(2, early.IterationsExecuted);
            Assert.IsTrue(early.StoppedEarly);
        }

        [Test]
        public void DataRetentionPolicy_PrunesExpiredRecords()
        {
            var now = new DateTime(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);
            var list = new List<(string Id, DateTime Ts)>
            {
                ("old", now.AddHours(-48)),
                ("new", now.AddMinutes(-10))
            };
            int removed = DataRetentionPolicy.PruneExpired(list, x => x.Ts, TimeSpan.FromHours(24), now);
            Assert.AreEqual(1, removed);
            Assert.AreEqual("new", list[0].Id);
        }
    }
}
