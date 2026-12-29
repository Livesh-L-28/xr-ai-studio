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
            var provider = new FakeProvider("test", new byte[] { 1, 2, 3 });
            Assert.IsTrue(registry.Register(provider));
            Assert.IsFalse(registry.Register(new FakeProvider("TEST", new byte[0])));
            CollectionAssert.AreEqual(new[] { "test" }, registry.ProviderIds);
            var service = new ImageGenerationService(registry);
            ImageGenerationResult result = await service.GenerateAsync("TEST", new ImageGenerationRequest { Prompt = "cube" });
            Assert.IsTrue(result.Succeeded);
            CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, result.ImageBytes);
            Assert.IsFalse((await service.GenerateAsync("unknown", new ImageGenerationRequest { Prompt = "cube" })).Succeeded);
            Assert.IsTrue(registry.Unregister("test"));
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
            public string ProviderId { get; }
            public FakeProvider(string id, byte[] bytes) { ProviderId = id; _bytes = bytes; }
            public Task<ImageGenerationResult> GenerateAsync(ImageGenerationRequest request, CancellationToken cancellationToken = default)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Task.FromResult(new ImageGenerationResult { Succeeded = true, ImageBytes = _bytes ?? Array.Empty<byte>() });
            }
        }
    }
}
