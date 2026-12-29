using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using XRAI.Toolkit.Runtime;
using XRAI.Toolkit.Runtime.Configuration;
using XRAI.Toolkit.Runtime.Knowledge;
using XRAI.Toolkit.Runtime.Vision;
using XRAI.Toolkit.Runtime.Workflow;
using XRAI.Toolkit.Studio.Editor;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiOcrIngestionTests
    {
        private sealed class VisionProvider : IVisionProvider
        {
            public string ProviderId => "vision-ocr-test";
            public bool SupportsOcr = true;
            public string ExtractedText = "Valve pressure limit is 120 psi. Inspect before restarting.";
            public VisionFrameRequest LastRequest;
            public int Calls;
            public bool SupportsTask(VisionTaskKind task) => task != VisionTaskKind.Ocr || SupportsOcr;
            public Task<VisionAnalysisResult> AnalyzeAsync(VisionFrameRequest request, CancellationToken cancellationToken = default)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Calls++;
                LastRequest = request;
                return Task.FromResult(new VisionAnalysisResult { Succeeded = true, Task = request.Task, ExtractedOcrText = ExtractedText });
            }
        }

        [Test]
        public async Task ScannedImageUsesConfiguredVisionOcrAndIndexesSourceAttributedChunks()
        {
            string folder = Path.Combine(Path.GetTempPath(), "xrai-ocr-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, "valve-label.png");
            File.WriteAllBytes(path, new byte[] { 0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a });
            var provider = new VisionProvider();
            var registry = new OcrProviderRegistry();
            Assert.IsTrue(registry.Register(new VisionOcrProviderAdapter(provider)));
            var service = new OcrService(registry);
            try
            {
                DocumentIngestionResult result = await DocumentIngestionService.IngestScannedDocumentAsync(
                    path, service, provider.ProviderId, "maintenance-kb", 90, 10, ChunkingStrategy.Sentence);
                Assert.IsTrue(result.Success, result.ErrorMessage);
                Assert.AreEqual("valve-label", result.DocumentId);
                Assert.AreEqual(".png", result.FileType);
                Assert.Greater(result.Chunks.Count, 0);
                Assert.AreEqual("valve-label", result.Chunks[0].DocumentId);
                Assert.AreEqual("valve-label.png", result.Chunks[0].SourceTitle);
                Assert.AreEqual("maintenance-kb", result.Chunks[0].Provenance);
                StringAssert.Contains("120 psi", result.Chunks[0].Content);
                Assert.AreEqual(VisionTaskKind.Ocr, provider.LastRequest.Task);
                Assert.AreEqual("image/png", provider.LastRequest.MimeType);
                CollectionAssert.AreEqual(File.ReadAllBytes(path), provider.LastRequest.ImageBytes);
            }
            finally { Directory.Delete(folder, true); }
        }

        [Test]
        public async Task ScannedDocumentRejectsUnsupportedFileAndUnavailableProviderWithoutFakeText()
        {
            string folder = Path.Combine(Path.GetTempPath(), "xrai-ocr-boundary-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            string unsupported = Path.Combine(folder, "scan.tiff");
            File.WriteAllBytes(unsupported, new byte[] { 1 });
            string pdf = Path.Combine(folder, "scan.pdf");
            File.WriteAllBytes(pdf, new byte[] { 0x25, 0x50, 0x44, 0x46 });
            var provider = new VisionProvider { SupportsOcr = false };
            var registry = new OcrProviderRegistry();
            var service = new OcrService(registry);
            try
            {
                DocumentIngestionResult unsupportedResult = await DocumentIngestionService.IngestScannedDocumentAsync(
                    unsupported, service, provider.ProviderId);
                Assert.IsFalse(unsupportedResult.Success);
                StringAssert.Contains("supports PDF", unsupportedResult.ErrorMessage);

                Assert.Throws<ArgumentException>(() => new VisionOcrProviderAdapter(provider));
                DocumentIngestionResult missing = await DocumentIngestionService.IngestScannedDocumentAsync(pdf, service, provider.ProviderId);
                Assert.IsFalse(missing.Success);
                StringAssert.Contains("not registered", missing.ErrorMessage);
            }
            finally { Directory.Delete(folder, true); }
        }

        [Test]
        public async Task OcrServiceBoundsInputAndOutputAndPreservesCancellation()
        {
            var provider = new VisionProvider();
            var registry = new OcrProviderRegistry();
            registry.Register(new VisionOcrProviderAdapter(provider));
            var service = new OcrService(registry);
            OcrExtractionResult wrongMime = await service.ExtractTextAsync(provider.ProviderId, new byte[] { 1 }, "text/plain");
            Assert.IsFalse(wrongMime.Succeeded);
            Assert.AreEqual(0, provider.Calls);

            using (var cancellation = new CancellationTokenSource())
            {
                cancellation.Cancel();
                Assert.CatchAsync<OperationCanceledException>(async () => await service.ExtractTextAsync(
                    provider.ProviderId, new byte[] { 1 }, "image/png", cancellationToken: cancellation.Token));
            }

            provider.ExtractedText = new string('x', OcrService.MaximumExtractedCharacters + 1);
            OcrExtractionResult oversized = await service.ExtractTextAsync(provider.ProviderId, new byte[] { 1 }, "image/png");
            Assert.IsFalse(oversized.Succeeded);
            StringAssert.Contains("one million", oversized.ErrorMessage);
        }

        [Test]
        public async Task SavedKnowledgeAndVisionProfilesConfigureOcrForActualRagWorkflowRetrieval()
        {
            string folder = Path.Combine(Path.GetTempPath(), "xrai-ocr-workflow-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            string imagePath = Path.Combine(folder, "serial-plate.png");
            File.WriteAllBytes(imagePath, new byte[] { 0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a });
            var vision = ScriptableObject.CreateInstance<XraiVisionManagerProfileAsset>();
            var knowledge = ScriptableObject.CreateInstance<KnowledgeBaseProfileAsset>();
            var provider = new VisionProvider { ExtractedText = "Serial plate shows valve model XP-72 and pressure limit 120 psi." };
            OcrService configured = null;
            OcrService previous = XraiToolkitServices.OcrService;
            try
            {
                vision.providerId = provider.ProviderId;
                vision.endpointUrl = "http://127.0.0.1:8765/vision";
                vision.bearerTokenEnvVarName = "OCR_TOKEN_NAME";
                knowledge.knowledgeBaseId = "ocr-rag-kb";
                knowledge.documentPath = imagePath;
                knowledge.ocrProviderId = vision.providerId;
                WorkflowNode node = XraiAdvancedManagementOperations.CreateKnowledgeNode(knowledge);
                Assert.AreEqual(vision.providerId, node.OcrProviderId);
                configured = XraiAdvancedManagementOperations.ConfigureOcrService(vision, provider);
                XraiToolkitServices.OcrService = configured;

                KnowledgeRetrievalResult result = await WorkflowRunner.ExecuteRagNodeAsync(node, "XP-72 pressure limit", CancellationToken.None);
                Assert.IsTrue(result.Supported);
                Assert.Greater(result.Evidence.Count, 0);
                StringAssert.Contains("120 psi", result.Evidence[0].Content);
                Assert.AreEqual("serial-plate", result.Evidence[0].DocumentId);
                Assert.AreEqual("serial-plate.png", result.Evidence[0].SourceTitle);
                Assert.AreEqual(1, provider.Calls);
            }
            finally
            {
                XraiToolkitServices.OcrService = previous;
                configured?.Dispose();
                UnityEngine.Object.DestroyImmediate(vision);
                UnityEngine.Object.DestroyImmediate(knowledge);
                Directory.Delete(folder, true);
            }
        }

        [Test]
        public void SceneOcrBindingRestoresRuntimeServiceAfterUnityLifecycle()
        {
            Assert.IsNull(XraiToolkitServices.OcrService, "Test requires an isolated runtime service registry.");
            var profile = ScriptableObject.CreateInstance<XraiVisionManagerProfileAsset>();
            var host = new GameObject("OCR runtime binding lifecycle test");
            try
            {
                profile.providerId = "scene-ocr";
                profile.endpointUrl = "http://127.0.0.1:8765/vision";
                var binding = host.AddComponent<OcrProviderRuntimeBinding>();
                binding.Profile = profile;
                Assert.IsTrue(binding.ConfigureNow());
                Assert.IsNotNull(XraiToolkitServices.OcrService);
                binding.ReleaseRuntimeService();
                Assert.IsNull(XraiToolkitServices.OcrService);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
                UnityEngine.Object.DestroyImmediate(profile);
            }
        }
    }
}
