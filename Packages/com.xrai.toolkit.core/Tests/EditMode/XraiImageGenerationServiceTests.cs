using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using XRAI.Toolkit.Runtime.Vision;

namespace XRAI.Toolkit.Core.Tests.EditMode
{
    public sealed class XraiImageGenerationServiceTests
    {
        [Test]
        public async Task RegistryResolvesProviderAndServiceReturnsProviderBytes()
        {
            var registry = new ImageGenerationProviderRegistry();
            var provider = new FakeProvider("test", new byte[] { 0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a });
            Assert.IsTrue(registry.Register(provider));
            Assert.IsFalse(registry.Register(new FakeProvider("TEST", Array.Empty<byte>())));
            CollectionAssert.AreEqual(new[] { "test" }, registry.ProviderIds);
            var service = new ImageGenerationService(registry);
            ImageGenerationResult result = await service.GenerateAsync("TEST", new ImageGenerationRequest { Prompt = "cube" });
            Assert.IsTrue(result.Succeeded);
            CollectionAssert.AreEqual(new byte[] { 0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a }, result.ImageBytes);
            Assert.AreEqual("image/png", result.MimeType);
            Assert.IsFalse((await service.GenerateAsync("unknown", new ImageGenerationRequest { Prompt = "cube" })).Succeeded);
            Assert.IsTrue(registry.Unregister("test"));
        }

        [Test]
        public async Task ServiceRejectsSuccessfulProvidersReturningInvalidImagePayloads()
        {
            var registry = new ImageGenerationProviderRegistry();
            registry.Register(new FakeProvider("empty", Array.Empty<byte>()));
            registry.Register(new FakeProvider("unsupported", new byte[] { 1 }, "text/html"));
            registry.Register(new FakeProvider("oversized", new byte[ImageGenerationService.MaximumImageBytes + 1]));
            var service = new ImageGenerationService(registry);

            ImageGenerationResult empty = await service.GenerateAsync("empty", new ImageGenerationRequest { Prompt = "cube" });
            Assert.IsFalse(empty.Succeeded);
            Assert.IsEmpty(empty.ImageBytes);
            StringAssert.Contains("empty image", empty.ErrorMessage);

            ImageGenerationResult unsupported = await service.GenerateAsync("unsupported", new ImageGenerationRequest { Prompt = "cube" });
            Assert.IsFalse(unsupported.Succeeded);
            Assert.IsEmpty(unsupported.ImageBytes);
            StringAssert.Contains("unsupported image type", unsupported.ErrorMessage);

            ImageGenerationResult oversized = await service.GenerateAsync("oversized", new ImageGenerationRequest { Prompt = "cube" });
            Assert.IsFalse(oversized.Succeeded);
            Assert.IsEmpty(oversized.ImageBytes);
            StringAssert.Contains("32 MiB", oversized.ErrorMessage);
        }

        [Test]
        public void ServicePropagatesCallerCancellation()
        {
            var registry = new ImageGenerationProviderRegistry();
            registry.Register(new FakeProvider("cancel", null));
            var service = new ImageGenerationService(registry);
            using (var cancellation = new CancellationTokenSource())
            {
                cancellation.Cancel();
                Assert.CatchAsync<OperationCanceledException>(async () => await service.GenerateAsync("cancel",
                    new ImageGenerationRequest { Prompt = "cube" }, cancellation.Token));
            }
        }

        private sealed class FakeProvider : IImageGenerationProvider
        {
            private readonly byte[] _bytes;
            private readonly string _mimeType;
            public string ProviderId { get; }
            public FakeProvider(string id, byte[] bytes, string mimeType = "image/png") { ProviderId = id; _bytes = bytes; _mimeType = mimeType; }
            public Task<ImageGenerationResult> GenerateAsync(ImageGenerationRequest request, CancellationToken cancellationToken = default)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Task.FromResult(new ImageGenerationResult { Succeeded = true, ImageBytes = _bytes ?? Array.Empty<byte>(), MimeType = _mimeType });
            }
        }
    }
}
