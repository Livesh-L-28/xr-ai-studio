using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace XRAI.Toolkit.Runtime.Vision
{
    public sealed class ImageGenerationRequest
    {
        public string Prompt = string.Empty;
        public int Width = 1024;
        public int Height = 1024;
    }

    public sealed class ImageGenerationResult
    {
        public bool Succeeded;
        public byte[] ImageBytes = Array.Empty<byte>();
        public string MimeType = "image/png";
        public string ErrorMessage = string.Empty;
    }

    /// <summary>
    /// Interchangeable external image generation provider contract (D10).
    /// </summary>
    public interface IImageGenerationProvider
    {
        string ProviderId { get; }
        Task<ImageGenerationResult> GenerateAsync(ImageGenerationRequest request, CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// Computes uniform frame sample indices for sampled-frame video understanding (D11).
    /// </summary>
    public static class VideoFrameSampler
    {
        public static IReadOnlyList<int> SelectSampleIndices(int totalFrames, int maxSamples)
        {
            if (totalFrames <= 0 || maxSamples <= 0) return Array.Empty<int>();
            if (totalFrames <= maxSamples)
            {
                var all = new int[totalFrames];
                for (int i = 0; i < totalFrames; i++) all[i] = i;
                return all;
            }
            var indices = new int[maxSamples];
            double step = (double)(totalFrames - 1) / (maxSamples - 1);
            for (int i = 0; i < maxSamples; i++)
                indices[i] = (int)Math.Round(i * step);
            return indices;
        }
    }
}
