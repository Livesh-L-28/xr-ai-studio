using System;
using System.Threading;
using System.Threading.Tasks;
using XRAI.Toolkit.Runtime.Vision;

namespace XRAI.Toolkit.Runtime.Knowledge
{
    /// <summary>Adapts a configured multimodal vision provider's OCR task to document ingestion.</summary>
    public sealed class VisionOcrProviderAdapter : IOcrProvider, IDisposable
    {
        private readonly IVisionProvider _vision;
        private readonly bool _ownsVisionProvider;
        public string ProviderId => _vision.ProviderId;

        public VisionOcrProviderAdapter(IVisionProvider vision, bool ownsVisionProvider = false)
        {
            _vision = vision ?? throw new ArgumentNullException(nameof(vision));
            _ownsVisionProvider = ownsVisionProvider;
            if (!_vision.SupportsTask(VisionTaskKind.Ocr))
                throw new ArgumentException("The configured vision provider does not support OCR.", nameof(vision));
        }

        public async Task<OcrExtractionResult> ExtractTextAsync(byte[] imageOrPdfBytes, string mimeType,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            VisionAnalysisResult result = await _vision.AnalyzeAsync(new VisionFrameRequest
            {
                ImageBytes = imageOrPdfBytes,
                MimeType = mimeType,
                Task = VisionTaskKind.Ocr,
                Prompt = "Extract all readable text while preserving line order. Return only extracted text."
            }, cancellationToken).ConfigureAwait(false);
            return new OcrExtractionResult
            {
                Succeeded = result?.Succeeded == true && !string.IsNullOrWhiteSpace(result.ExtractedOcrText),
                ExtractedText = result?.ExtractedOcrText ?? string.Empty,
                ErrorMessage = result?.ErrorMessage ?? string.Empty
            };
        }

        public void Dispose()
        {
            if (_ownsVisionProvider) (_vision as IDisposable)?.Dispose();
        }
    }
}
