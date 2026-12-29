using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace XRAI.Toolkit.Runtime.Knowledge
{
    public sealed class DocumentIngestionResult
    {
        public bool Success { get; set; }
        public string DocumentId { get; set; } = string.Empty;
        public string FileType { get; set; } = string.Empty;
        public string ErrorMessage { get; set; } = string.Empty;
        public List<KnowledgeEvidence> Chunks { get; } = new List<KnowledgeEvidence>();
    }

    public interface IExternalDocumentParser
    {
        bool CanParse(string extension);
        bool TryExtractText(string filePath, out string text, out string error);
    }

    /// <summary>
    /// Local document ingestion for TXT, Markdown (.md), CSV, JSON, Unity TextAsset, and uncompressed text PDFs,
    /// indexing directly into InMemoryKnowledgeProvider with source metadata and chunk overlap.
    /// Reports clearly when compressed/scanned PDFs require an external parsing/OCR service.
    /// </summary>
    public enum ChunkingStrategy
    {
        FixedSize,
        Sentence,
        Paragraph
    }

    public static class DocumentIngestionService
    {
        private static readonly List<IExternalDocumentParser> ExternalParsers = new List<IExternalDocumentParser>();

        public static void RegisterExternalParser(IExternalDocumentParser parser)
        {
            if (parser != null && !ExternalParsers.Contains(parser)) ExternalParsers.Add(parser);
        }

        public static DocumentIngestionResult IngestText(string text, string documentId, string sourceTitle,
            string knowledgeBaseId = "kb-local", int chunkSizeChars = 400, int overlapChars = 60,
            ChunkingStrategy strategy = ChunkingStrategy.FixedSize)
        {
            if (string.IsNullOrWhiteSpace(documentId)) throw new ArgumentException("Document ID is required.");
            var result = new DocumentIngestionResult { DocumentId = documentId, FileType = ".text" };
            return ChunkTextIntoResult(result, documentId, sourceTitle ?? documentId, text,
                knowledgeBaseId, chunkSizeChars, overlapChars, strategy);
        }

        public static DocumentIngestionResult IngestTextAsset(UnityEngine.TextAsset asset, string knowledgeBaseId = "kb-local", int chunkSizeChars = 400, int overlapChars = 60, ChunkingStrategy strategy = ChunkingStrategy.FixedSize)
        {
            var res = new DocumentIngestionResult();
            if (asset == null) { res.ErrorMessage = "TextAsset is null."; return res; }
            res.DocumentId = asset.name;
            res.FileType = ".textasset";
            return ChunkTextIntoResult(res, asset.name, asset.name, asset.text, knowledgeBaseId, chunkSizeChars, overlapChars, strategy);
        }

        public static DocumentIngestionResult IngestFile(string filePath, string knowledgeBaseId = "kb-local", int chunkSizeChars = 400, int overlapChars = 60, ChunkingStrategy strategy = ChunkingStrategy.FixedSize)
        {
            var res = new DocumentIngestionResult();
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            {
                res.ErrorMessage = $"File not found: '{filePath}'.";
                return res;
            }

            string ext = Path.GetExtension(filePath).ToLowerInvariant();
            string docId = Path.GetFileNameWithoutExtension(filePath);
            string title = Path.GetFileName(filePath);
            res.DocumentId = docId;
            res.FileType = ext;

            string text = string.Empty;
            if (ext == ".txt" || ext == ".md" || ext == ".json")
            {
                text = File.ReadAllText(filePath, Encoding.UTF8);
            }
            else if (ext == ".csv")
            {
                text = ParseCsvToReadableLines(File.ReadAllLines(filePath, Encoding.UTF8));
            }
            else if (ext == ".pdf")
            {
                if (!TryExtractUncompressedPdfText(File.ReadAllBytes(filePath), out text, out string pdfErr))
                {
                    res.ErrorMessage = pdfErr;
                    return res;
                }
            }
            else
            {
                IExternalDocumentParser parser = ExternalParsers.FirstOrDefault(p => p.CanParse(ext));
                if (parser == null)
                {
                    res.ErrorMessage = $"Unsupported file extension '{ext}'. Supported: .txt, .md, .csv, .json, TextAsset, .pdf (uncompressed text).";
                    return res;
                }
                if (!parser.TryExtractText(filePath, out text, out string extErr))
                {
                    res.ErrorMessage = extErr;
                    return res;
                }
            }

            return ChunkTextIntoResult(res, docId, title, text, knowledgeBaseId, chunkSizeChars, overlapChars, strategy);
        }

        /// <summary>
        /// Uses an explicitly configured OCR provider for scanned PDFs or raster images, then indexes
        /// attributable text chunks through the same local ingestion path as text documents.
        /// </summary>
        public static async Task<DocumentIngestionResult> IngestScannedDocumentAsync(string filePath, OcrService ocrService,
            string providerId, string knowledgeBaseId = "kb-local", int chunkSizeChars = 400, int overlapChars = 60,
            ChunkingStrategy strategy = ChunkingStrategy.FixedSize, CancellationToken cancellationToken = default)
        {
            var result = new DocumentIngestionResult();
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            {
                result.ErrorMessage = "Scanned document file was not found.";
                return result;
            }
            if (ocrService == null)
            {
                result.ErrorMessage = "Configure an OCR service before ingesting scanned documents.";
                return result;
            }

            string extension = Path.GetExtension(filePath).ToLowerInvariant();
            string mimeType = extension == ".pdf" ? "application/pdf" : extension == ".png" ? "image/png" :
                (extension == ".jpg" || extension == ".jpeg") ? "image/jpeg" : extension == ".webp" ? "image/webp" : string.Empty;
            if (string.IsNullOrEmpty(mimeType))
            {
                result.ErrorMessage = "Scanned OCR ingestion supports PDF, PNG, JPEG, and WebP files.";
                return result;
            }

            var info = new FileInfo(filePath);
            result.DocumentId = Path.GetFileNameWithoutExtension(filePath);
            result.FileType = extension;
            if (info.Length <= 0 || info.Length > OcrService.MaximumInputBytes)
            {
                result.ErrorMessage = "Scanned document must be between 1 byte and 16 MiB.";
                return result;
            }

            byte[] bytes;
            try { bytes = File.ReadAllBytes(filePath); }
            catch (IOException) { result.ErrorMessage = "Scanned document could not be read."; return result; }
            catch (UnauthorizedAccessException) { result.ErrorMessage = "Scanned document could not be read."; return result; }
            OcrExtractionResult extraction = await ocrService.ExtractTextAsync(providerId, bytes, mimeType, filePath, cancellationToken).ConfigureAwait(false);
            if (!extraction.Succeeded)
            {
                result.ErrorMessage = extraction.ErrorMessage;
                return result;
            }
            return ChunkTextIntoResult(result, result.DocumentId, Path.GetFileName(filePath), extraction.ExtractedText,
                knowledgeBaseId, chunkSizeChars, overlapChars, strategy);
        }

        private static DocumentIngestionResult ChunkTextIntoResult(
            DocumentIngestionResult res, string docId, string title, string text,
            string knowledgeBaseId, int chunkSizeChars, int overlapChars, ChunkingStrategy strategy)
        {

            if (string.IsNullOrWhiteSpace(text))
            {
                res.ErrorMessage = "Document contained no extractable text.";
                return res;
            }

            int size = Math.Max(80, chunkSizeChars);
            int overlap = Math.Clamp(overlapChars, 0, size / 2);
            string normalized = text.Replace("\r\n", "\n").Trim();

            if (strategy == ChunkingStrategy.Paragraph || strategy == ChunkingStrategy.Sentence)
            {
                string[] units = strategy == ChunkingStrategy.Paragraph
                    ? normalized.Split(new[] { "\n\n" }, StringSplitOptions.RemoveEmptyEntries)
                    : Regex.Split(normalized, @"(?<=[\.!\?])\s+");
                var buf = new StringBuilder();
                int idx = 1;
                foreach (string u in units)
                {
                    string unit = u.Trim();
                    if (string.IsNullOrEmpty(unit)) continue;
                    if (buf.Length > 0 && buf.Length + unit.Length + 1 > size)
                    {
                        res.Chunks.Add(new KnowledgeEvidence
                        {
                            DocumentId = docId,
                            ChunkId = $"{docId}-c{idx}",
                            SourceTitle = title,
                            PageLabel = idx.ToString(),
                            Content = buf.ToString().Trim(),
                            Provenance = knowledgeBaseId ?? "kb-local"
                        });
                        idx++;
                        buf.Clear();
                    }
                    if (buf.Length > 0) buf.Append(' ');
                    buf.Append(unit);
                }
                if (buf.Length > 0)
                {
                    res.Chunks.Add(new KnowledgeEvidence
                    {
                        DocumentId = docId,
                        ChunkId = $"{docId}-c{idx}",
                        SourceTitle = title,
                        PageLabel = idx.ToString(),
                        Content = buf.ToString().Trim(),
                        Provenance = knowledgeBaseId ?? "kb-local"
                    });
                }
                res.Success = res.Chunks.Count > 0;
                return res;
            }

            int step = Math.Max(1, size - overlap);
            int fixedIdx = 1;
            for (int pos = 0; pos < normalized.Length; pos += step)
            {
                string chunk = normalized.Substring(pos, Math.Min(size, normalized.Length - pos)).Trim();
                if (!string.IsNullOrEmpty(chunk))
                {
                    res.Chunks.Add(new KnowledgeEvidence
                    {
                        DocumentId = docId,
                        ChunkId = $"{docId}-c{fixedIdx}",
                        SourceTitle = title,
                        PageLabel = fixedIdx.ToString(),
                        Content = chunk,
                        Provenance = knowledgeBaseId ?? "kb-local"
                    });
                    fixedIdx++;
                }
                if (pos + size >= normalized.Length) break;
            }
            res.Success = res.Chunks.Count > 0;
            return res;
        }

        private static string ParseCsvToReadableLines(string[] lines)
        {
            if (lines == null || lines.Length == 0) return string.Empty;
            string[] headers = lines[0].Split(',');
            var sb = new StringBuilder();
            for (int i = 1; i < lines.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(lines[i])) continue;
                string[] cols = lines[i].Split(',');
                var pairs = new List<string>();
                for (int c = 0; c < Math.Min(headers.Length, cols.Length); c++)
                {
                    pairs.Add($"{headers[c].Trim()}: {cols[c].Trim()}");
                }
                sb.AppendLine(string.Join(" | ", pairs));
            }
            return sb.ToString();
        }

        private static bool TryExtractUncompressedPdfText(byte[] pdfBytes, out string extracted, out string error)
        {
            extracted = string.Empty;
            string raw = Encoding.ASCII.GetString(pdfBytes);
            if (!raw.StartsWith("%PDF-", StringComparison.Ordinal))
            {
                error = "Invalid PDF file header.";
                return false;
            }

            // Extract literal text inside PDF Tj / TJ operators for uncompressed text streams
            var matches = Regex.Matches(raw, @"\(([^()\\]*(?:\\.[^()\\]*)*)\)\s*Tj");
            var sb = new StringBuilder();
            foreach (Match m in matches)
            {
                string val = m.Groups[1].Value.Replace("\\(", "(").Replace("\\)", ")").Replace("\\\\", "\\");
                if (!string.IsNullOrWhiteSpace(val)) sb.AppendLine(val);
            }

            extracted = sb.ToString().Trim();
            if (string.IsNullOrWhiteSpace(extracted))
            {
                error = "Compressed or scanned PDF detected: connect an external PDF/OCR ingestion service (no fake local PDF OCR is performed).";
                return false;
            }
            error = string.Empty;
            return true;
        }
    }
}
