using System.Collections;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using VRBuilder.Core;
using XRAI.Toolkit.Runtime.Context;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Evaluation;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Session;
using XRAI.Toolkit.VRBuilder;
using XRAI.Toolkit.VRBuilder.Behaviors;
using XRAI.Toolkit.VRBuilder.Conditions;

namespace XRAI.Toolkit.Tests.PlayMode
{
    /// <summary>
    /// Proves cross-domain reusability of the exact same com.xrai.vrbuilder.toolkit package
    /// across two independent public domains: Generic Equipment and Generic Printer.
    /// </summary>
    public class ToolkitPhase7CrossDomainTests
    {
        private sealed class DomainAwareMockProvider : IAiAssistantProvider
        {
            public string ProviderName => "DomainAwareMockProvider";

            public Task<AiQueryResponse> QueryAsync(AiQueryRequest request, CancellationToken cancellationToken)
            {
                string kb = request.KnowledgeBaseId ?? "none";
                string cited = request.Context != null && request.Context.Properties.TryGetValue("retrieved_chunk_ids", out string ids)
                    ? ids.Split(',')[0]
                    : "unknown";

                return Task.FromResult(new AiQueryResponse
                {
                    ContractVersion = request.ContractVersion,
                    RequestId = request.RequestId,
                    SessionId = request.SessionId,
                    ContextId = request.Context?.ContextId,
                    Status = AiRequestStatus.Succeeded,
                    Answer = $"[{kb}] Guidance based on {cited}.",
                    Citations = new List<AiCitation> { new AiCitation { ChunkId = cited, SectionTitle = kb } },
                    ResponseOrigin = "cross_domain_test_provider",
                    VerificationStatus = "unverified",
                    BackendVerified = false
                });
            }
        }

        [SetUp]
        public void SetUp()
        {
            AiSessionManager.ResetAll();
            ContextManager.ResetAll();
            AiToolkitRuntimeRegistry.Provider = new DomainAwareMockProvider();
            AiToolkitRuntimeRegistry.ContextProvider = new ContextManager();
        }

        [UnityTest]
        public IEnumerator SamePackage_RunsIndependentPublicDomains_WithoutCoreChanges()
        {
            // Domain A: Generic Equipment (power control + access panel)
            var equipGo = new GameObject("GenericEquipment");
            var equipSem = equipGo.AddComponent<SemanticSceneObject>();
            equipSem.SemanticId = "equip_panel";
            equipSem.SetObservedValue("panel_closed", "true");
            equipSem.SetObservedValue("power", "off");

            AiToolkitRuntimeRegistry.KnowledgeProvider = new InMemoryKnowledgeProvider(new[]
            {
                new KnowledgeEvidence { DocumentId = "eq-doc", ChunkId = "eq-chk-1", SourceTitle = "Equipment Manual", Content = "Ensure access panel is closed before toggling main power.", Provenance = "kb-equipment" }
            });
            AiToolkitRuntimeRegistry.ActiveEvaluationProfile = new EvaluationProfile
            {
                ProfileId = "equip-profile",
                Domain = "generic_equipment",
                AllowedActions = new List<string> { "toggle_power" },
                AllowedTargetObjects = new List<string> { "equip_panel" },
                RequiredPreconditions = new Dictionary<string, string> { { "observed:equip_panel.panel_closed", "true" } }
            };

            var askEquip = new AskAiAssistantBehavior("How do I power on?", "sess-equip", "kb-equipment");
            IStageProcess pEq = askEquip.GetActivatingProcess();
            pEq.Start();
            while (pEq.Update().MoveNext()) yield return null;
            pEq.End();

            var evalEq = new EvaluateAiResponseBehavior("sess-equip", "toggle_power", "equip_panel");
            IStageProcess pEvEq = evalEq.GetActivatingProcess();
            pEvEq.Start();
            while (pEvEq.Update().MoveNext()) yield return null;
            pEvEq.End();

            equipSem.SetObservedValue("power", "on");
            var obsEq = new ObservedStateValidationCondition("equip_panel", "power", "on");
            IStageProcess cEq = obsEq.GetActiveProcess();
            cEq.Start();
            Assert.IsFalse(cEq.Update().MoveNext());
            cEq.End();
            Assert.IsTrue(obsEq.Data.IsCompleted);
            Object.Destroy(equipGo);
            yield return null;

            // Domain B: Generic Printer (paper tray + toner)
            var printerGo = new GameObject("GenericPrinter");
            var printerSem = printerGo.AddComponent<SemanticSceneObject>();
            printerSem.SemanticId = "tray_1";
            printerSem.SetObservedValue("tray_closed", "true");
            printerSem.SetObservedValue("paper_loaded", "false");

            AiToolkitRuntimeRegistry.KnowledgeProvider = new InMemoryKnowledgeProvider(new[]
            {
                new KnowledgeEvidence { DocumentId = "pr-doc", ChunkId = "pr-chk-1", SourceTitle = "Printer Guide", Content = "Open tray 1 and load A4 paper.", Provenance = "kb-printer" }
            });
            AiToolkitRuntimeRegistry.ActiveEvaluationProfile = new EvaluationProfile
            {
                ProfileId = "printer-profile",
                Domain = "generic_printer",
                AllowedActions = new List<string> { "load_paper" },
                AllowedTargetObjects = new List<string> { "tray_1" }
            };

            var askPrinter = new AskAiAssistantBehavior("How do I load paper?", "sess-printer", "kb-printer");
            IStageProcess pPr = askPrinter.GetActivatingProcess();
            pPr.Start();
            while (pPr.Update().MoveNext()) yield return null;
            pPr.End();

            printerSem.SetObservedValue("paper_loaded", "true");
            var obsPr = new ObservedStateValidationCondition("tray_1", "paper_loaded", "true");
            IStageProcess cPr = obsPr.GetActiveProcess();
            cPr.Start();
            Assert.IsFalse(cPr.Update().MoveNext());
            cPr.End();
            Assert.IsTrue(obsPr.Data.IsCompleted);
            Object.Destroy(printerGo);
            yield return null;
        }
    }
}
