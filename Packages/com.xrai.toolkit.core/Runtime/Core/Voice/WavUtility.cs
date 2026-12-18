using System;
using UnityEngine;

namespace XRAI.Toolkit.Runtime.Voice
{
    /// <summary>
    /// Lightweight PCM16 WAV decoder for converting synthesized TTS WAV bytes into Unity AudioClips.
    /// </summary>
    public static class WavUtility
    {
        public static bool TryCreateAudioClip(byte[] wavBytes, string clipName, out AudioClip clip, out string error)
        {
            clip = null;
            error = string.Empty;
            if (wavBytes == null || wavBytes.Length < 44)
            {
                error = "WAV data is null or smaller than 44-byte header.";
                return false;
            }

            if (wavBytes[0] != 'R' || wavBytes[1] != 'I' || wavBytes[2] != 'F' || wavBytes[3] != 'F' ||
                wavBytes[8] != 'W' || wavBytes[9] != 'A' || wavBytes[10] != 'V' || wavBytes[11] != 'E')
            {
                error = "Invalid RIFF/WAVE header.";
                return false;
            }

            int channels = BitConverter.ToInt16(wavBytes, 22);
            int sampleRate = BitConverter.ToInt32(wavBytes, 24);
            int bitsPerSample = BitConverter.ToInt16(wavBytes, 34);
            if (channels <= 0 || sampleRate <= 0 || bitsPerSample != 16)
            {
                error = $"Unsupported WAV format (channels={channels}, sampleRate={sampleRate}, bits={bitsPerSample}).";
                return false;
            }

            int pos = 12;
            int dataOffset = -1;
            int dataSize = 0;
            while (pos + 8 <= wavBytes.Length)
            {
                string chunkId = System.Text.Encoding.ASCII.GetString(wavBytes, pos, 4);
                int chunkSize = BitConverter.ToInt32(wavBytes, pos + 4);
                if (chunkId == "data")
                {
                    dataOffset = pos + 8;
                    dataSize = Math.Min(chunkSize, wavBytes.Length - dataOffset);
                    break;
                }
                pos += 8 + Math.Max(0, chunkSize);
            }

            if (dataOffset < 0 || dataSize <= 0)
            {
                error = "WAV 'data' chunk not found.";
                return false;
            }

            int sampleCount = dataSize / 2;
            int frameCount = sampleCount / channels;
            var samples = new float[sampleCount];
            for (int i = 0; i < sampleCount; i++)
            {
                short pcm = BitConverter.ToInt16(wavBytes, dataOffset + i * 2);
                samples[i] = pcm / 32768f;
            }

            clip = AudioClip.Create(string.IsNullOrWhiteSpace(clipName) ? "XRAI_TTS" : clipName, frameCount, channels, sampleRate, false);
            clip.SetData(samples, 0);
            return true;
        }

        public static byte[] EncodePcm16Wav(AudioClip clip, int maxSampleCount = -1)
        {
            if (clip == null) return Array.Empty<byte>();
            int totalSamples = clip.samples * clip.channels;
            int count = maxSampleCount > 0 ? Math.Min(totalSamples, maxSampleCount * clip.channels) : totalSamples;
            if (count <= 0) return Array.Empty<byte>();

            var samples = new float[count];
            clip.GetData(samples, 0);
            return EncodePcm16Wav(samples, clip.channels, clip.frequency);
        }

        public static byte[] EncodePcm16Wav(float[] samples, int channels, int sampleRate)
        {
            if (samples == null || samples.Length == 0 || channels <= 0 || sampleRate <= 0)
                return Array.Empty<byte>();

            int dataSize = samples.Length * 2;
            var wav = new byte[44 + dataSize];

            // RIFF header
            wav[0] = (byte)'R'; wav[1] = (byte)'I'; wav[2] = (byte)'F'; wav[3] = (byte)'F';
            Buffer.BlockCopy(BitConverter.GetBytes(36 + dataSize), 0, wav, 4, 4);
            wav[8] = (byte)'W'; wav[9] = (byte)'A'; wav[10] = (byte)'V'; wav[11] = (byte)'E';

            // fmt chunk
            wav[12] = (byte)'f'; wav[13] = (byte)'m'; wav[14] = (byte)'t'; wav[15] = (byte)' ';
            Buffer.BlockCopy(BitConverter.GetBytes(16), 0, wav, 16, 4);
            Buffer.BlockCopy(BitConverter.GetBytes((short)1), 0, wav, 20, 2); // PCM
            Buffer.BlockCopy(BitConverter.GetBytes((short)channels), 0, wav, 22, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(sampleRate), 0, wav, 24, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(sampleRate * channels * 2), 0, wav, 28, 4);
            Buffer.BlockCopy(BitConverter.GetBytes((short)(channels * 2)), 0, wav, 32, 2);
            Buffer.BlockCopy(BitConverter.GetBytes((short)16), 0, wav, 34, 2);

            // data chunk
            wav[36] = (byte)'d'; wav[37] = (byte)'a'; wav[38] = (byte)'t'; wav[39] = (byte)'a';
            Buffer.BlockCopy(BitConverter.GetBytes(dataSize), 0, wav, 40, 4);

            for (int i = 0; i < samples.Length; i++)
            {
                float clamped = Math.Clamp(samples[i], -1f, 1f);
                short pcm = (short)(clamped * 32767f);
                Buffer.BlockCopy(BitConverter.GetBytes(pcm), 0, wav, 44 + i * 2, 2);
            }
            return wav;
        }
    }
}
