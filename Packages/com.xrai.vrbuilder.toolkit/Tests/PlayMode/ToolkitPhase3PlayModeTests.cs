using System.Collections;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine.TestTools;
using VRBuilder.Core;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Session;
using XRAI.Toolkit.VRBuilder;
using XRAI.Toolkit.VRBuilder.Behaviors;
using XRAI.Toolkit.VRBuilder.Conditions;

namespace XRAI.Toolkit.Tests.PlayMode
{
    public class ToolkitPhase3PlayModeTests
    {
        private sealed class GroundedTestProvider : IAiAssistantProvider
        {
            private readonly string _citedChunkId;
            public string ProviderName => "GroundedTestProvider";
            public GroundedTestProvider(string citedChunkId) => _citedChunkId = citedChunkId;

            public Task<AiQueryResponse> QueryAsync(AiQueryRequest request, CancellationToken cancellationToken)
            {
                return Task.FromResult(new AiQueryResponse
                {
                    ContractVersion = request.ContractVersion,
                    RequestId = request.RequestId,
                    SessionId = request.SessionId,
                    ContextId = request.Context?.ContextId,
                    Status = AiRequestStatus.Succeeded,
                    Answer = "Press power switch.",
                    Citations = new List<AiCitation> { new AiCitation { ChunkId = _citedChunkId, SectionTitle = "Power" } },
                    ResponseOrigin = "test_rag",
                    VerificationStatus = "unverified",
                    BackendVerified = false
                });
            }
        }

        [SetUp]
        public void SetUp()
        {
            AiSessionManager.ResetAll();
            AiToolkitRuntimeRegistry.Provider = null;
            AiToolkitRuntimeRegistry.KnowledgeProvider = null;
        }

        [UnityTest]
        public IEnumerator RequestGroundedGuidance_RetrievesEvidence_ValidatesCitations_AndActivatesConditions()
        {
            AiToolkitRuntimeRegistry.KnowledgeProvider = new InMemoryKnowledgeProvider(new[]
            {
                new KnowledgeEvidence { DocumentId = "d1", ChunkId = "chk-power-1", SourceTitle = "Power", Content = "Press the power switch.", Provenance = "kb-1" }
            });
            AiToolkitRuntimeRegistry.Provider = new GroundedTestProvider("chk-power-1");

            var beh = new RequestGroundedGuidanceBehavior("How to use power switch?", "sess-rag-1", "kb-1");
            var evCond = new EvidenceAvailableCondition("sess-rag-1");
            var citCond = new CitationValidCondition("sess-rag-1");

            IStageProcess proc = beh.GetActivatingProcess();
            proc.Start();
            IEnumerator loop = proc.Update();
            while (loop.MoveNext()) yield return loop.Current;
            proc.End();

            IStageProcess evProc = evCond.GetActiveProcess();
            evProc.Start();
            Assert.IsFalse(evProc.Update().MoveNext());
            evProc.End();
            Assert.IsTrue(evCond.Data.IsCompleted);

            IStageProcess citProc = citCond.GetActiveProcess();
            citProc.Start();
            Assert.IsFalse(citProc.Update().MoveNext());
            citProc.End();
            Assert.IsTrue(citCond.Data.IsCompleted);
        }
    }
}
