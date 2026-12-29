using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace XRAI.Toolkit.Runtime.Vision
{
    /// <summary>Thread-safe registry for host-configured image-generation providers.</summary>
    public sealed class ImageGenerationProviderRegistry
    {
        private readonly object _gate = new object();
        private readonly Dictionary<string, IImageGenerationProvider> _providers =
            new Dictionary<string, IImageGenerationProvider>(StringComparer.OrdinalIgnoreCase);

        public bool Register(IImageGenerationProvider provider)
        {
            if (provider == null) throw new ArgumentNullException(nameof(provider));
            if (string.IsNullOrWhiteSpace(provider.ProviderId)) throw new ArgumentException("ProviderId is required.", nameof(provider));
            lock (_gate)
            {
                if (_providers.ContainsKey(provider.ProviderId)) return false;
                _providers.Add(provider.ProviderId, provider);
                return true;
            }
        }

        public bool TryGet(string providerId, out IImageGenerationProvider provider)
        {
            lock (_gate)
            {
                provider = null;
                return !string.IsNullOrWhiteSpace(providerId) && _providers.TryGetValue(providerId, out provider);
            }
        }

        public bool Unregister(string providerId)
        {
            lock (_gate) return !string.IsNullOrWhiteSpace(providerId) && _providers.Remove(providerId);
        }

        public IReadOnlyList<string> ProviderIds
        {
            get { lock (_gate) return _providers.Keys.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray(); }
        }
    }

    /// <summary>Stable runtime entry point shared by Unity components and the developer SDK.</summary>
    public sealed class ImageGenerationService
    {
        private readonly ImageGenerationProviderRegistry _registry;
        public ImageGenerationService(ImageGenerationProviderRegistry registry)
            => _registry = registry ?? throw new ArgumentNullException(nameof(registry));

        public async Task<ImageGenerationResult> GenerateAsync(string providerId, ImageGenerationRequest request,
            CancellationToken cancellationToken = default)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            if (!_registry.TryGet(providerId, out IImageGenerationProvider provider))
                return new ImageGenerationResult { Succeeded = false, ErrorMessage = "Image generation provider is not registered." };
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                ImageGenerationResult result = await provider.GenerateAsync(request, cancellationToken).ConfigureAwait(false);
                return result ?? new ImageGenerationResult { Succeeded = false, ErrorMessage = "Image generation provider returned no result." };
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception)
            {
                return new ImageGenerationResult { Succeeded = false, ErrorMessage = "Image generation provider failed." };
            }
        }
    }
}
