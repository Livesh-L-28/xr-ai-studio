using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using XRAI.Toolkit.Components;
using XRAI.Toolkit.Runtime.Actions;
using XRAI.Toolkit.Runtime.Agents;
using XRAI.Toolkit.Runtime.Contracts;
using XRAI.Toolkit.Runtime.Evaluation;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Memory;
using XRAI.Toolkit.Runtime.Providers;
using XRAI.Toolkit.Runtime.Voice;
using XRAI.Toolkit.Standalone.Editor;

namespace XRAI.Toolkit.Tests.EditMode
{
    public class ToolkitPhase14UniversalEditModeTests
    {
        [Test]
        public void ActionRegistry_EnforcesParamsPermissionsPreconditionsAndConfirmation()
        {
            var reg = new AiActionRegistry();
            bool invoked = false;
            reg.Register(new AiActionDefinition
            {
                ActionId = "set_temp",
                TargetObjectId = "hvac",
                RequiresConfirmation = true,
                Parameters = new List<AiActionParameterSchema> { new AiActionParameterSchema { Name = "celsius", ParameterType = "number", Required = true } },
                Handler = _ => invoked = true
            });

            var profile = new EvaluationProfile
            {
                AllowedActions = new List<string> { "set_temp" },
                AllowedTargetObjects = new List<string> { "hvac" },
                RequiredPreconditions = new Dictionary<string, string> { { "power", "on" } }
            };

            // Unregistered action rejected
            Assert.IsTrue(reg.Execute(new ProposedAction { ActionId = "rm_rf", TargetObjectId = "hvac" }, profile).Rejected);
            // Non-numeric param rejected
            Assert.IsTrue(reg.Execute(new ProposedAction { ActionId = "set_temp", TargetObjectId = "hvac", Parameters = new Dictionary<string, string> { { "celsius", "hot" } } }, profile, new Dictionary<string, string> { { "power", "on" } }).Rejected);
            // Unmet precondition rejected
            Assert.IsTrue(reg.Execute(new ProposedAction { ActionId = "set_temp", TargetObjectId = "hvac", Parameters = new Dictionary<string, string> { { "celsius", "22" } } }, profile, new Dictionary<string, string> { { "power", "off" } }).Rejected);
            // Missing confirmation awaits confirmation
            AiActionExecutionResult needConf = reg.Execute(new ProposedAction { ActionId = "set_temp", TargetObjectId = "hvac", Parameters = new Dictionary<string, string> { { "celsius", "22" } } }, profile, new Dictionary<string, string> { { "power", "on" } }, userConfirmed: false);
            Assert.IsTrue(needConf.AwaitingConfirmation);
            Assert.IsFalse(invoked);

            // Confirmed + valid executes
            AiActionExecutionResult ok = reg.Execute(new ProposedAction { ActionId = "set_temp", TargetObjectId = "hvac", Parameters = new Dictionary<string, string> { { "celsius", "22" } } }, profile, new Dictionary<string, string> { { "power", "on" } }, userConfirmed: true);
            Assert.IsTrue(ok.Executed);
            Assert.IsTrue(invoked);
        }

        [Test]
        public void BoundedAiAgent_EnforcesMaxIterationsAndTracesExecution()
        {
            var reg = new AiActionRegistry();
            reg.Register(new AiActionDefinition { ActionId = "step_action", TargetObjectId = "obj1" });
            var agent = new BoundedAiAgent(new MockAiAssistantProvider(), reg);
            BoundedAgentResult res = agent.RunAsync("Complete task", "sess-ag", new BoundedAgentOptions { MaxIterations = 3, RequireToolApproval = false }).GetAwaiter().GetResult();
            Assert.IsTrue(res.Completed);
            Assert.AreEqual(1, res.Trace.Count);
        }

        [Test]
        public void DocumentIngestion_SupportsTxtMdCsvAndTextPdf_RejectsCompressedPdf()
        {
            string tmpDir = Path.Combine(Path.GetTempPath(), $"xrai_ingest_{Guid.NewGuid():N}");
            Directory.CreateDirectory(tmpDir);
            try
            {
                string txt = Path.Combine(tmpDir, "guide.txt");
                File.WriteAllText(txt, "Step 1: Close panel. Step 2: Press power.");
                DocumentIngestionResult rTxt = DocumentIngestionService.IngestFile(txt);
                Assert.IsTrue(rTxt.Success);
                Assert.GreaterOrEqual(rTxt.Chunks.Count, 1);

                string csv = Path.Combine(tmpDir, "parts.csv");
                File.WriteAllText(csv, "Part,Action\nPanel,Close\nPower,Toggle");
                DocumentIngestionResult rCsv = DocumentIngestionService.IngestFile(csv);
                Assert.IsTrue(rCsv.Success);
                Assert.IsTrue(rCsv.Chunks[0].Content.Contains("Part: Panel | Action: Close"));

                string textPdf = Path.Combine(tmpDir, "simple.pdf");
                File.WriteAllText(textPdf, "%PDF-1.4\nBT (Close the safety cover) Tj ET\n%%EOF");
                DocumentIngestionResult rPdf = DocumentIngestionService.IngestFile(textPdf);
                Assert.IsTrue(rPdf.Success);
                Assert.IsTrue(rPdf.Chunks[0].Content.Contains("Close the safety cover"));

                string compPdf = Path.Combine(tmpDir, "compressed.pdf");
                File.WriteAllText(compPdf, "%PDF-1.4\nstream\nXYZBINARY\nendstream\n%%EOF");
                DocumentIngestionResult rComp = DocumentIngestionService.IngestFile(compPdf);
                Assert.IsFalse(rComp.Success);
                Assert.IsTrue(rComp.ErrorMessage.Contains("external"));
            }
            finally
            {
                Directory.Delete(tmpDir, true);
            }
        }

        [Test]
        public void MultimodalImageHelper_EnforcesConsentSizeAndRateLimit()
        {
            MultimodalImageHelper.ResetRateLimitForTests();
            var tex = new Texture2D(16, 16);
            try
            {
                Assert.IsFalse(MultimodalImageHelper.TryPrepareTexture(tex, new MultimodalQueryOptions { UserConsented = false }, out _, out string errConsent, 10.0));
                Assert.IsTrue(errConsent.Contains("consent"));

                Assert.IsTrue(MultimodalImageHelper.TryPrepareTexture(tex, new MultimodalQueryOptions { UserConsented = true, MinIntervalSeconds = 2f }, out AiImageInput img, out _, 10.0));
                Assert.IsFalse(string.IsNullOrEmpty(img.Base64Data));

                // Rate limit check at 10.5s (< 2s)
                Assert.IsFalse(MultimodalImageHelper.TryPrepareTexture(tex, new MultimodalQueryOptions { UserConsented = true, MinIntervalSeconds = 2f }, out _, out string errRate, 10.5));
                Assert.IsTrue(errRate.Contains("rate limit"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(tex);
            }
        }

        [Test]
        public void PersistentMemory_OptInOnly_RedactsAndDeletesCleanly()
        {
            string path = Path.Combine(Path.GetTempPath(), $"xrai_pmem_{Guid.NewGuid():N}.json");
            try
            {
                var turns = new[] { new ConversationTurn("user", "Header Authorization: Bearer secret_xyz", DateTime.UtcNow) };
                PersistentMemoryStore.SaveSession("s-optout", turns, "sum", enablePersistence: false, overridePath: path);
                Assert.IsFalse(File.Exists(path));

                PersistentMemoryStore.SaveSession("s-optin", turns, "sum", enablePersistence: true, overridePath: path);
                Assert.IsTrue(File.Exists(path));
                PersistentSessionRecord loaded = PersistentMemoryStore.LoadSession("s-optin", path);
                Assert.IsNotNull(loaded);
                Assert.IsFalse(loaded.Turns[0].Content.Contains("secret_xyz"));

                Assert.IsTrue(PersistentMemoryStore.DeleteSession("s-optin", path));
                Assert.IsNull(PersistentMemoryStore.LoadSession("s-optin", path));
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
            }
        }

        [Test]
        public void CapabilityRouter_AndOllamaStreaming_WorkAsExpected()
        {
            var ollama = new OllamaLlmProvider(new LlmGenerationOptions { ProviderKind = LlmProviderKind.Ollama, EndpointUrl = "http://127.0.0.1:11434", Model = "qwen3:4b", MaxTokens = 32 });
            IAiAssistantProvider chosen = CapabilityProviderRouter.SelectProvider(new IAiAssistantProvider[] { new MockAiAssistantProvider(), ollama }, requireVision: true, requireStreaming: true, requireLocalPrivacy: true);
            Assert.AreSame(ollama, chosen);

            LlmModelDiscoveryResult disc = ollama.DiscoverModelsAsync().GetAwaiter().GetResult();
            if (disc.Success && disc.Models.Contains("qwen3:4b"))
            {
                var deltas = new List<string>();
                AiQueryResponse resp = ollama.QueryStreamingAsync(new AiQueryRequest { Question = "Say OK." }, d => deltas.Add(d), CancellationToken.None).GetAwaiter().GetResult();
                Assert.AreEqual(AiRequestStatus.Succeeded, resp.Status);
                Assert.Greater(deltas.Count, 0);
            }
        }

        [Test]
        public void UniversalTemplates_All10InstantiateWithoutErrors()
        {
            IReadOnlyList<UniversalTemplatePreset> templates = QuickStartOnboardingWindow.GetTemplates();
            Assert.AreEqual(10, templates.Count);
            foreach (UniversalTemplatePreset p in templates)
            {
                GameObject go = QuickStartOnboardingWindow.InstantiateTemplateInScene(p.Kind, LlmProviderKind.Mock, "", "");
                Assert.IsNotNull(go.GetComponent<AiAssistantComponent>());
                UnityEngine.Object.DestroyImmediate(go);
            }
        }
    }
}
