using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using XRAI.Toolkit.Runtime.Tools;
using XRAI.Toolkit.Runtime.Vision;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiBatchD11H04Tests
    {
        [Test]
        public void VideoFrameSampler_SelectsUniformIndices()
        {
            var idx = VideoFrameSampler.SelectSampleIndices(100, 5);
            Assert.AreEqual(5, idx.Count);
            Assert.AreEqual(0, idx[0]);
            Assert.AreEqual(99, idx[4]);
        }

        [Test]
        public async Task SafeReadOnlyDatabaseTool_AllowsSelectAndBlocksMutations()
        {
            var tool = new SafeReadOnlyDatabaseTool("db_ro", "RO DB", (sql, ct) => Task.FromResult("rows=1"));
            var drop = await tool.ExecuteAsync(new Dictionary<string, string> { { "sql", "DROP TABLE users" } }, false, CancellationToken.None);
            Assert.IsTrue(drop.Rejected);

            var ok = await tool.ExecuteAsync(new Dictionary<string, string> { { "sql", "SELECT name FROM equipment" } }, false, CancellationToken.None);
            Assert.IsTrue(ok.Succeeded);
            Assert.AreEqual("rows=1", ok.Output);
        }
    }
}
