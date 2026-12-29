using System;
using System.Text;

namespace XRAI.Toolkit.Runtime.Voice
{
    /// <summary>Checks the actual RIFF chunks and PCM16 format without creating Unity objects.</summary>
    public static class WaveAudioValidator
    {
        public static bool IsSupportedPcm16(byte[] bytes)
        {
            if (bytes == null || bytes.Length < 46 || !Match(bytes, 0, "RIFF") || !Match(bytes, 8, "WAVE") ||
                (long)Read32(bytes, 4) + 8 != bytes.Length) return false;
            bool formatSeen = false, dataSeen = false;
            int channels = 0, blockAlign = 0;
            uint dataSize = 0;
            long offset = 12;
            while (offset + 8 <= bytes.Length)
            {
                int start = (int)offset;
                uint length = Read32(bytes, start + 4);
                long payload = offset + 8;
                long next = payload + length + (length & 1);
                if (next > bytes.Length || next <= offset) return false;
                if (Match(bytes, start, "fmt "))
                {
                    if (formatSeen || length < 16) return false;
                    int fmt = (int)payload;
                    channels = Read16(bytes, fmt + 2);
                    uint rate = Read32(bytes, fmt + 4);
                    uint byteRate = Read32(bytes, fmt + 8);
                    blockAlign = Read16(bytes, fmt + 12);
                    if (Read16(bytes, fmt) != 1 || Read16(bytes, fmt + 14) != 16 || channels < 1 || channels > 8 ||
                        rate < 8000 || rate > 192000 || blockAlign != channels * 2 || byteRate != rate * blockAlign) return false;
                    formatSeen = true;
                }
                else if (Match(bytes, start, "data"))
                {
                    if (dataSeen || length == 0) return false;
                    dataSize = length;
                    dataSeen = true;
                }
                offset = next;
            }
            return offset == bytes.Length && formatSeen && dataSeen && dataSize % blockAlign == 0;
        }

        private static bool Match(byte[] bytes, int offset, string text)
            => offset >= 0 && offset + text.Length <= bytes.Length && Encoding.ASCII.GetString(bytes, offset, text.Length) == text;
        private static int Read16(byte[] bytes, int offset) => bytes[offset] | (bytes[offset + 1] << 8);
        private static uint Read32(byte[] bytes, int offset)
            => (uint)bytes[offset] | ((uint)bytes[offset + 1] << 8) | ((uint)bytes[offset + 2] << 16) | ((uint)bytes[offset + 3] << 24);
    }
}
