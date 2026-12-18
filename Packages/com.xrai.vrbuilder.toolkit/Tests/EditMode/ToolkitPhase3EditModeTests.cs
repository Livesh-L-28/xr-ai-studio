using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.VRBuilder.Editor.MenuItems;

namespace XRAI.Toolkit.Tests.EditMode
{
    public class ToolkitPhase3EditModeTests
    {
        private static List<KnowledgeEvidence> SampleCorpus() => new List<KnowledgeEvidence>
        {
            new KnowledgeEvidence { DocumentId = "doc-a", ChunkId = "chk-1", SourceTitle = "Power Control", PageLabel = "2", Content = "Press the main power switch to energize the panel.", Provenance = "kb-equip" },
            new KnowledgeEvidence { DocumentId = "doc-b", ChunkId = "chk-2", SourceTitle = "Printer Tray", PageLabel = "5", Content = "Load A4 paper into tray 1.", Provenance = "kb-printer" }
        };

        [Test]
        public void InMemoryKnowledgeProvider_HandlesInKb_OutOfKb_AndKbFiltering()
        {
            var provider = new InMemoryKnowledgeProvider(SampleCorpus());

            KnowledgeRetrievalResult inKb = provider.RetrieveAsync(new KnowledgeQuery { KnowledgeBaseId = "kb-equip", QueryText = "power switch", TopK = 2 }, CancellationToken.None).Result;
            Assert.AreEqual(KnowledgeRetrievalStatus.Succeeded, inKb.Status);
            Assert.AreEqual(1, inKb.Evidence.Count);
            Assert.AreEqual("chk-1", inKb.Evidence[0].ChunkId);

            KnowledgeRetrievalResult outOfKb = provider.RetrieveAsync(new KnowledgeQuery { KnowledgeBaseId = "kb-equip", QueryText = "refrigerant compressor", TopK = 2 }, CancellationToken.None).Result;
            Assert.AreEqual(KnowledgeRetrievalStatus.Empty, outOfKb.Status);
            Assert.AreEqual(0, outOfKb.Evidence.Count);

            KnowledgeRetrievalResult wrongKb = provider.RetrieveAsync(new KnowledgeQuery { KnowledgeBaseId = "kb-printer", QueryText = "power switch", TopK = 2 }, CancellationToken.None).Result;
            Assert.AreEqual(KnowledgeRetrievalStatus.Empty, wrongKb.Status);
        }

        [Test]
        public void InMemoryKnowledgeProvider_HandlesUnsupportedRetrieval()
        {
            var provider = new InMemoryKnowledgeProvider(SampleCorpus(), supportsDirectRetrieval: false);
            KnowledgeRetrievalResult res = provider.RetrieveAsync(new KnowledgeQuery { QueryText = "power" }, CancellationToken.None).Result;

            Assert.IsFalse(res.Supported);
            Assert.AreEqual(KnowledgeRetrievalStatus.Unsupported, res.Status);
        }

        [Test]
        public void CitationValidator_DetectsMissing_Invalid_Duplicate_AndUnverifiedCitations()
        {
            var retrieval = new KnowledgeRetrievalResult
            {
                Supported = true,
                Status = KnowledgeRetrievalStatus.Succeeded,
                Evidence = new List<KnowledgeEvidence> { new KnowledgeEvidence { DocumentId = "d1", ChunkId = "chk-1", SourceTitle = "S1" } }
            };

            // Invalid + duplicate citations
            var respBad = new AiQueryResponse
            {
                Status = AiRequestStatus.Succeeded,
                Answer = "Answer",
                Citations = new List<AiCitation>
                {
                    new AiCitation { ChunkId = "chk-1" },
                    new AiCitation { ChunkId = "chk-1" },
                    new AiCitation { ChunkId = "chk-nonexistent" }
                }
            };

            CitationValidationReport badReport = KnowledgeCitationValidator.Validate(respBad, retrieval);
            Assert.IsTrue(badReport.EvidenceRetrieved);
            Assert.IsTrue(badReport.HasDuplicateCitations);
            Assert.IsTrue(badReport.HasUnresolvedCitations);
            Assert.IsFalse(badReport.CitationsResolveToEvidence);
            Assert.IsFalse(badReport.IndependentlyVerifiedSupport);

            // Missing citations
            var respEmpty = new AiQueryResponse { Status = AiRequestStatus.Succeeded, Answer = "No cite" };
            CitationValidationReport emptyReport = KnowledgeCitationValidator.Validate(respEmpty, retrieval);
            Assert.IsFalse(emptyReport.CitationStructureValid);
        }

        [Test]
        public void RagMenuItems_ExposeExpectedCategories()
        {
            Assert.AreEqual("XR AI Toolkit/RAG/Request Grounded Guidance", new RequestGroundedGuidanceMenuItem().DisplayedName);
            Assert.AreEqual("XR AI Toolkit/Conditions/Evidence Available", new EvidenceAvailableMenuItem().DisplayedName);
            Assert.AreEqual("XR AI Toolkit/Conditions/Citation Valid", new CitationValidMenuItem().DisplayedName);
        }
    }
}
