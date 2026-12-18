using System;
using UnityEngine;

namespace XRAI.Toolkit.Runtime.Providers
{
    [Serializable]
    public sealed class AiImageInput
    {
        public string MimeType = "image/png";
        public string Base64Data = string.Empty;
        public int Width;
        public int Height;
        public int ByteLength;
    }

    [Serializable]
    public sealed class MultimodalQueryOptions
    {
        public bool RequireExplicitConsent = true;
        public bool UserConsented = false;
        public int MaxImageBytes = 2 * 1024 * 1024; // 2 MB
        public float MinIntervalSeconds = 2.0f;
    }

    /// <summary>
    /// Explicit, consent-gated, size-limited and rate-limited multimodal image helper.
    /// Never continuously transmits camera frames by default.
    /// </summary>
    public static class MultimodalImageHelper
    {
        private static double _lastTransmissionTimeSec = -999.0;

        public static bool TryPrepareTexture(
            Texture2D texture,
            MultimodalQueryOptions options,
            out AiImageInput imageInput,
            out string error,
            double currentTimeSec = -1.0)
        {
            imageInput = null;
            if (options == null) options = new MultimodalQueryOptions();

            if (options.RequireExplicitConsent && !options.UserConsented)
            {
                error = "Multimodal image transmission requires explicit user consent.";
                return false;
            }
            if (texture == null)
            {
                error = "Texture2D is null.";
                return false;
            }

            double now = currentTimeSec >= 0.0 ? currentTimeSec : Time.realtimeSinceStartupAsDouble;
            if (now - _lastTransmissionTimeSec < options.MinIntervalSeconds)
            {
                error = $"Multimodal rate limit active ({options.MinIntervalSeconds:0.#}s minimum interval).";
                return false;
            }

            byte[] png = texture.EncodeToPNG();
            if (png == null || png.Length == 0)
            {
                error = "Failed to encode Texture2D to PNG.";
                return false;
            }
            if (png.Length > options.MaxImageBytes)
            {
                error = $"Encoded image ({png.Length} bytes) exceeds MaxImageBytes ({options.MaxImageBytes}).";
                return false;
            }

            _lastTransmissionTimeSec = now;
            imageInput = new AiImageInput
            {
                MimeType = "image/png",
                Base64Data = Convert.ToBase64String(png),
                Width = texture.width,
                Height = texture.height,
                ByteLength = png.Length
            };
            error = string.Empty;
            return true;
        }

        public static void ResetRateLimitForTests() => _lastTransmissionTimeSec = -999.0;
    }
}
