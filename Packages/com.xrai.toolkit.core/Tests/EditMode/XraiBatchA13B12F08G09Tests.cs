using System.Threading.Tasks;
using NUnit.Framework;
using XRAI.Toolkit.Runtime.Context;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Memory;
using XRAI.Toolkit.Runtime.Providers;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiBatchA13B12F08G09Tests
    {
        [Test]
        public void FineTunedModelDescriptor_PrefersFineTunedId()
        {
            var d = new FineTunedModelDescriptor { BaseModelId = "llama3.2:3b", FineTunedModelId = "ft:xr-v1" };
            Assert.AreEqual("ft:xr-v1", d.ResolveEffectiveModelId());
            d.FineTunedModelId = "";
            Assert.AreEqual("llama3.2:3b", d.ResolveEffectiveModelId());
        }

        [Test]
        public async Task AgenticRagController_StopsWhenSufficientEvidenceFound()
        {
            var res = await AgenticRagController.RetrieveUntilSufficientAsync("valve", 3, (q, attempt, ct) =>
            {
                if (attempt == 1)
                    return Task.FromResult<System.Collections.Generic.IReadOnlyList<RankedEvidenceItem>>(
                        new[] { new RankedEvidenceItem { ChunkId = "c1", Content = "found" } });
                return Task.FromResult<System.Collections.Generic.IReadOnlyList<RankedEvidenceItem>>(new RankedEvidenceItem[0]);
            });
            Assert.IsTrue(res.SufficientEvidence);
            Assert.AreEqual(2, res.RetrievalAttempts);
        }

        [Test]
        public void AdaptiveHintProvider_ClampsAttemptIndex()
        {
            var hints = new AdaptiveHintProvider(new[] { "Check power", "Inspect fuse F1", "Replace fuse F1" });
            Assert.AreEqual("Check power", hints.GetHintForAttempt(0));
            Assert.AreEqual("Replace fuse F1", hints.GetHintForAttempt(9));
        }

        [Test]
        public void MemoryInspectorService_InspectsExportsAndDeletes()
        {
            const string sid = "inspect-test-session";
            SessionMemoryStore.ClearSession(sid);
            SessionMemoryStore.AppendTurn(sid, "user", "hello");
            Assert.AreEqual(1, MemoryInspectorService.Inspect(sid).Count);
            Assert.IsTrue(MemoryInspectorService.ExportJson(sid).Contains("hello"));
            MemoryInspectorService.DeleteSession(sid);
            Assert.AreEqual(0, MemoryInspectorService.Inspect(sid).Count);
        }
    }
}
