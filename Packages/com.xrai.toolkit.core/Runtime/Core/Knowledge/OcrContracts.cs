using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace XRAI.Toolkit.Runtime.Knowledge
{
    public sealed class OcrExtractionResult
    {
        public bool Succeeded;
        public string ExtractedText = string.Empty;
        public string SourcePath = string.Empty;
        public string ErrorMessage = string.Empty;
    }

    /// <summary>
    /// Interchangeable OCR adapter contract for scanned PDF/image document ingestion (B03).
    /// </summary>
    public interface IOcrProvider
    {
        string ProviderId { get; }
        Task<OcrExtractionResult> ExtractTextAsync(byte[] imageOrPdfBytes, string mimeType, CancellationToken cancellationToken = default);
    }

    public sealed class OcrProviderRegistry : IDisposable
    {
        private readonly object _gate = new object();
        private readonly Dictionary<string, IOcrProvider> _providers = new Dictionary<string, IOcrProvider>(StringComparer.OrdinalIgnoreCase);

        public bool Register(IOcrProvider provider)
        {
            if (provider == null) throw new ArgumentNullException(nameof(provider));
            if (string.IsNullOrWhiteSpace(provider.ProviderId)) throw new ArgumentException("OCR provider ID is required.", nameof(provider));
            lock (_gate)
            {
                if (_providers.ContainsKey(provider.ProviderId)) return false;
                _providers.Add(provider.ProviderId, provider);
                return true;
            }
        }

        public bool TryGet(string providerId, out IOcrProvider provider)
        {
            lock (_gate)
            {
                provider = null;
                return !string.IsNullOrWhiteSpace(providerId) && _providers.TryGetValue(providerId, out provider);
            }
        }

        public bool Unregister(string providerId)
        {
            IOcrProvider removed = null;
            lock (_gate)
            {
                if (!string.IsNullOrWhiteSpace(providerId)) _providers.TryGetValue(providerId, out removed);
                if (removed != null) _providers.Remove(providerId);
            }
            (removed as IDisposable)?.Dispose();
            return removed != null;
        }

        public void Dispose()
        {
            IOcrProvider[] providers;
            lock (_gate) { providers = _providers.Values.Distinct().ToArray(); _providers.Clear(); }
            foreach (IOcrProvider provider in providers) (provider as IDisposable)?.Dispose();
        }
    }

    /// <summary>Bounded, interchangeable OCR runtime entry point for scanned documents and images.</summary>
    public sealed class OcrService : IDisposable
    {
        public const int MaximumInputBytes = 16 * 1024 * 1024;
        public const int MaximumExtractedCharacters = 1_000_000;
        private readonly OcrProviderRegistry _registry;

        public OcrService(OcrProviderRegistry registry)
            => _registry = registry ?? throw new ArgumentNullException(nameof(registry));

        public async Task<OcrExtractionResult> ExtractTextAsync(string providerId, byte[] input, string mimeType,
            string sourcePath = "", CancellationToken cancellationToken = default)
        {
            if (input == null || input.Length == 0)
                return Failure(sourcePath, "OCR input is empty.");
            if (input.Length > MaximumInputBytes)
                return Failure(sourcePath, "OCR input exceeds the 16 MiB limit.");
            if (!IsSupportedMimeType(mimeType))
                return Failure(sourcePath, "OCR input must be PNG, JPEG, WebP, or PDF.");
            if (!_registry.TryGet(providerId, out IOcrProvider provider))
                return Failure(sourcePath, "OCR provider is not registered.");

            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                OcrExtractionResult result = await provider.ExtractTextAsync(input, mimeType.Trim().ToLowerInvariant(), cancellationToken).ConfigureAwait(false);
                if (result == null || !result.Succeeded || string.IsNullOrWhiteSpace(result.ExtractedText))
                    return Failure(sourcePath, "OCR provider did not extract readable text.");
                if (result.ExtractedText.Length > MaximumExtractedCharacters)
                    return Failure(sourcePath, "OCR output exceeds the one million character limit.");
                return new OcrExtractionResult
                {
                    Succeeded = true,
                    ExtractedText = result.ExtractedText,
                    SourcePath = string.IsNullOrWhiteSpace(result.SourcePath) ? sourcePath ?? string.Empty : result.SourcePath
                };
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception) { return Failure(sourcePath, "OCR provider failed. Check its health and redacted diagnostics."); }
        }

        private static bool IsSupportedMimeType(string mimeType)
        {
            string value = mimeType?.Trim();
            return string.Equals(value, "image/png", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(value, "image/jpeg", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(value, "image/webp", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(value, "application/pdf", StringComparison.OrdinalIgnoreCase);
        }

        private static OcrExtractionResult Failure(string source, string message)
            => new OcrExtractionResult { Succeeded = false, SourcePath = source ?? string.Empty, ErrorMessage = message };

        public void Dispose() => _registry.Dispose();
    }
}
