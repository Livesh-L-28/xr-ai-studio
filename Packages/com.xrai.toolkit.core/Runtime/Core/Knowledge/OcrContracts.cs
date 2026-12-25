using System;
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
}
